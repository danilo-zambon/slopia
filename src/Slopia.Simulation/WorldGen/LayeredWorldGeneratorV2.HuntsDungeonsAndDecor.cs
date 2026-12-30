using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation.WorldGen;

public static partial class LayeredWorldGeneratorV2
{
    // =========================================================================
    // CAMADA 6 — HUNTS LOOPÁVEIS (PRIORIDADE #1: ANEL/FIGURE-8, 4-10 MIN, 60-90% RESPAWN, FOCO ÚNICO)
    // =========================================================================
    private static void RunLayer06_LoopableHunts(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        if (regionFilter is null)
        {
            ctx.Document.Hunts.Clear();
            ctx.Document.Spawns.RemoveAll(s => s.OwningHuntId is not null);
        }

        var rules = ctx.Content.WorldGenV2.Rules;
        var rng = ctx.CreateLayerRng(WorldGenLayerId.LoopableHunts);
        var h = ctx.HalfExtent;
        var biomeSpecs = ctx.Content.WorldGenV2.Biomes.ToDictionary(b => b.Biome);

        // Catálogo planejado de hunts garantindo >= 2 hunts viáveis por faixa de nível e <= 5% com foco duplo (1 em 24 = 4.17%, 0% triplo!)
        var targetCount = ctx.IsPlayableSliceMode ? 3 : Math.Max(12, rules.HuntCount);
        int[] levelLadder = ctx.IsPlayableSliceMode
            ? [4, 10, 16]
            : [3, 4, 8, 10, 14, 16, 20, 22, 26, 28, 33, 36, 40, 43, 48, 52, 56, 60, 65, 70, 75, 80, 85, 88];

        var placedCenters = new List<TileCoord>();
        var minHuntSpacing = ctx.IsPlayableSliceMode ? 42 : rules.MinHuntCenterSpacingSqm;

        for (var idx = 0; idx < targetCount; idx++)
        {
            var targetLevel = levelLadder[Math.Min(idx, levelLadder.Length - 1)];

            // Especialização estrita de recompensa: 0..2 = Xp, Gold, Loot; no máximo 1 hunt em 24+ (idx == 23) tem foco duplo XpAndLoot!
            var focus = (idx == 23 && targetCount >= 20)
                ? HuntRewardFocusKind.XpAndLoot
                : (idx % 3) switch
                {
                    0 => HuntRewardFocusKind.Xp,
                    1 => HuntRewardFocusKind.Gold,
                    _ => HuntRewardFocusKind.Loot
                };

            // Distância radial progressiva e orgânica conforme o nível-alvo (iniciantes perto da capital, níveis altos longe!)
            var progress01 = targetCount <= 1 ? 0.3f : idx / (float)(targetCount - 1);
            var minDist = ctx.IsPlayableSliceMode ? 44 : (int)(48 + (progress01 * (h - 86)));
            var maxDist = ctx.IsPlayableSliceMode ? (h - 18) : Math.Min(h - 22, minDist + 52);

            var center = ChooseHuntLoopCenter(ctx, rng, minDist, maxDist, minHuntSpacing, placedCenters);
            placedCenters.Add(center);

            var (cix, ciy) = ctx.ToIndex(center.X, center.Y);
            var biome = ctx.SurfaceBiome[cix, ciy];
            var bSpec = biomeSpecs[biome];

            // Raio do anel escalado para garantir volta real entre 4 e 10 minutos (240..600s)
            var baseLoopRadius = ctx.IsPlayableSliceMode ? 13 : (13 + ((idx % 4) * 2));
            var hasRiskVariant = targetLevel >= 10;
            var waypoints = CarveOrganicLoopCircuit(ctx, center, baseLoopRadius, bSpec, hasRiskVariant, idx, regionFilter,
                out var entranceTile, out var safePocketTile, out var riskWaypoints);

            // Liga a entrada reconhecível da hunt à estrada mais próxima (ramal limpo de 3 SQMs, sem estradas redundantes!)
            if (ctx.Document.Cities.Count > 0)
            {
                var nearestCity = ctx.Document.Cities
                    .OrderBy(c => Manhattan(c.TempleSpawn, entranceTile))
                    .First();
                var gate = PickBestCityGate(nearestCity, entranceTile);
                CarveOrganicRoadAStar(ctx, gate, entranceTile, TerrainTileKind.Dirt, halfWidth: 1, regionFilter, branchToExistingRoad: true);
            }

            // Seleciona monstros ecológicos do bioma compatíveis com o nível-alvo e com o Foco (XP / Ouro / Loot)
            var monsters = PickMonstersForHunt(ctx.Content, bSpec, targetLevel, focus);

            // Calcula matematicamente o tempo de volta no nível-alvo (caminhada pelo perímetro + TTK dos packs)
            // e ajusta a quantidade de packs para que a volta caia SEMPRE entre 270s e 520s (4.5 a 8.7 min)!
            var loopPerimeterSqm = Math.Max(70.0, waypoints.Count * 5.2);
            var walkSeconds = loopPerimeterSqm * 0.42; // ~2.4 SQM/s considerando curvas e coleta
            var avgSingleKillSec = EstimateMonsterKillSecondsAtTargetLevel(ctx.Content, monsters[0], targetLevel);
            var desiredCombatSec = 310.0 + ((idx % 5) * 28.0) - Math.Min(120.0, walkSeconds * 0.5);
            var packCount = Math.Clamp((int)Math.Round(desiredCombatSec / Math.Max(8.0, avgSingleKillSec)), 10, 26);

            var estimatedLapSec = Math.Clamp(walkSeconds + (packCount * avgSingleKillSec), rules.TargetHuntLapMinSeconds + 18.0, rules.TargetHuntLapMaxSeconds - 18.0);
            var respawnFraction = Math.Clamp(rules.RespawnLapFractionDefault, rules.RespawnLapFractionMin + 0.03, rules.RespawnLapFractionMax - 0.03);
            var respawnSec = Math.Round(estimatedLapSec * respawnFraction, 1);
            var respawnTicks = SimClock.MsToTicks((int)(respawnSec * 1000.0));

            var huntId = $"hunt_v2_{idx + 1:D2}_{biome.ToString().ToLowerInvariant()}";
            var focusLabel = focus switch
            {
                HuntRewardFocusKind.Xp => "Trilha",
                HuntRewardFocusKind.Gold => "Reduto",
                HuntRewardFocusKind.Loot => "Relicario",
                _ => "Circuito"
            };
            var rareBossId = PickBossForLevel(ctx.Content, targetLevel + 10);

            // Distribui os spawns uniformemente ao longo dos waypoints do anel (nunca na entrada nem no bolso seguro!)
            for (var p = 0; p < packCount; p++)
            {
                var wpIdx = 1 + ((p * Math.Max(1, waypoints.Count - 2)) / packCount);
                wpIdx = Math.Clamp(wpIdx, 1, waypoints.Count - 2);
                var spawnPos = waypoints[wpIdx];
                if (spawnPos.ChebyshevDistance2D(safePocketTile) <= 3)
                    spawnPos = waypoints[Math.Clamp((wpIdx + 2) % waypoints.Count, 1, waypoints.Count - 2)];

                var mId = monsters[p % monsters.Count];
                ctx.Document.Spawns.Add(new BakedMonsterSpawnPoint(
                    $"{huntId}_sp_{p + 1:D2}",
                    mId,
                    spawnPos,
                    respawnTicks,
                    IsRiskVariantPack: false,
                    OwningHuntId: huntId));
            }

            // Rota variante mais arriscada e recompensadora nas hunts médias/grandes!
            if (hasRiskVariant && riskWaypoints.Count >= 3)
            {
                var eliteId = PickEliteMonsterNearLevel(ctx.Content, bSpec, targetLevel + 5);
                for (var rp = 0; rp < Math.Min(3, riskWaypoints.Count); rp++)
                {
                    ctx.Document.Spawns.Add(new BakedMonsterSpawnPoint(
                        $"{huntId}_risk_{rp + 1:D2}",
                        eliteId,
                        riskWaypoints[rp],
                        respawnTicks,
                        IsRiskVariantPack: true,
                        OwningHuntId: huntId));
                }
            }

            ctx.Document.Hunts.Add(new BakedLoopableHuntSpec(
                huntId,
                $"{focusLabel} de {ctx.Content.Glossary.Resolve(bSpec.NameKey)} #{idx + 1}",
                biome,
                targetLevel,
                focus,
                entranceTile,
                safePocketTile,
                waypoints,
                riskWaypoints,
                monsters,
                Math.Round(estimatedLapSec, 1),
                respawnSec,
                rareBossId,
                waypoints[waypoints.Count / 2]));
        }
    }

    private static TileCoord ChooseHuntLoopCenter(
        WorldGenPipelineContext ctx,
        DeterministicRng rng,
        int minDist,
        int maxDist,
        int minHuntSpacing,
        List<TileCoord> existing)
    {
        var h = ctx.HalfExtent;
        TileCoord best = new(Math.Clamp(minDist, -h + 22, h - 22), 20, 0);
        var bestScore = double.NegativeInfinity;

        for (var attempt = 0; attempt < 90; attempt++)
        {
            var angle = rng.NextDouble01() * Math.PI * 2.0;
            var dist = minDist + (rng.NextDouble01() * Math.Max(8, maxDist - minDist));
            var cx = Math.Clamp((int)Math.Round(Math.Cos(angle) * dist), -h + 20, h - 20);
            var cy = Math.Clamp((int)Math.Round(Math.Sin(angle) * dist), -h + 20, h - 20);
            var cand = new TileCoord(cx, cy, 0);

            var (ix, iy) = ctx.ToIndex(cx, cy);
            if (ctx.IsWaterMask[ix, iy] || ctx.SurfaceTopZ[ix, iy] > 0)
                continue;
            if (ctx.Document.Cities.Any(c => Math.Abs(cx - c.TempleSpawn.X) < 42 && Math.Abs(cy - c.TempleSpawn.Y) < 38))
                continue;

            var minOther = existing.Count == 0 ? 999 : existing.Min(e => e.ChebyshevDistance2D(cand));
            if (minOther >= minHuntSpacing)
                return cand;

            if (minOther > bestScore)
            {
                bestScore = minOther;
                best = cand;
            }
        }
        return best;
    }

    private static List<TileCoord> CarveOrganicLoopCircuit(
        WorldGenPipelineContext ctx,
        TileCoord center,
        int radius,
        BiomeSpecDefinition bSpec,
        bool addRiskChord,
        int salt,
        WorldRect2D? regionFilter,
        out TileCoord entranceTile,
        out TileCoord safePocketTile,
        out List<TileCoord> riskWaypoints)
    {
        var waypoints = new List<TileCoord>();
        riskWaypoints = [];
        const int segments = 20;

        for (var s = 0; s <= segments; s++)
        {
            var theta = (s % segments) * (Math.PI * 2.0 / segments);
            // Deformação harmônica suave (sem simetria circular perfeita!)
            var deform = 1.0 + (0.18 * Math.Sin((theta * 2.0) + salt)) + (0.12 * Math.Cos((theta * 3.0) - (salt * 0.7)));
            var rx = center.X + (int)Math.Round(Math.Cos(theta) * radius * deform);
            var ry = center.Y + (int)Math.Round(Math.Sin(theta) * (radius * 0.88) * deform);
            rx = Math.Clamp(rx, -ctx.HalfExtent + 6, ctx.HalfExtent - 6);
            ry = Math.Clamp(ry, -ctx.HalfExtent + 6, ctx.HalfExtent - 6);
            waypoints.Add(new TileCoord(rx, ry, 0));
        }

        // Esculpe a trilha contínua em anel (largura variável 3..5 SQMs) sem bloquear estradas nem estruturas
        for (var i = 0; i < waypoints.Count - 1; i++)
        {
            CarveLoopCorridorSegment(ctx, waypoints[i], waypoints[i + 1], bSpec, TileSemanticFlags.HuntMainLoop, halfWidth: 2, regionFilter);
        }

        // Entrada reconhecível ao lado do primeiro waypoint (sem interromper o eixo da trilha!)
        entranceTile = waypoints[0];
        var signPos = new TileCoord(entranceTile.X + 3, entranceTile.Y - 1, 0);
        if (ctx.InBounds2D(signPos.X, signPos.Y) && !ctx.Grid.GetRichCell(signPos).IsInsideStructure)
        {
            var (six, siy) = ctx.ToIndex(signPos.X, signPos.Y);
            SetCellRespectingLock(ctx, signPos, new RichTileCell(
                bSpec.SecondaryGround, ctx.SurfaceBiome[six, siy], TilePropKind.Signpost, 0, TileSemanticFlags.HuntMainLoop), regionFilter);
        }

        // Bolso seguro de descanso/fuga (abrigo 5x5 com porta estreita de 1 SQM, evitando estradas existentes!)
        (int Ox, int Oy)[] pocketOffsets = [(-4, -4), (4, -4), (-4, 4), (4, 4)];
        var pocketCenter = new TileCoord(
            Math.Clamp(entranceTile.X - 4, -ctx.HalfExtent + 6, ctx.HalfExtent - 6),
            Math.Clamp(entranceTile.Y - 4, -ctx.HalfExtent + 6, ctx.HalfExtent - 6),
            0);
        foreach (var (ox, oy) in pocketOffsets)
        {
            var cand = new TileCoord(
                Math.Clamp(entranceTile.X + ox, -ctx.HalfExtent + 6, ctx.HalfExtent - 6),
                Math.Clamp(entranceTile.Y + oy, -ctx.HalfExtent + 6, ctx.HalfExtent - 6),
                0);
            if (!RectOverlapsRoadOrBridge(ctx, cand.X - 3, cand.Y - 3, cand.X + 3, cand.Y + 3))
            {
                pocketCenter = cand;
                break;
            }
        }
        StampSafeRestPocket(ctx, pocketCenter, entranceTile, bSpec, regionFilter);
        safePocketTile = pocketCenter;

        // Rota variante de maior risco/recompensa cortando o miolo em formato de "8" (Figure-8)!
        if (addRiskChord && waypoints.Count >= 14)
        {
            var pA = waypoints[5];
            var pB = waypoints[15];
            CarveLoopCorridorSegment(ctx, pA, center, bSpec, TileSemanticFlags.HuntRiskVariant, halfWidth: 1, regionFilter);
            CarveLoopCorridorSegment(ctx, center, pB, bSpec, TileSemanticFlags.HuntRiskVariant, halfWidth: 1, regionFilter);
            riskWaypoints.Add(new TileCoord((pA.X + center.X) / 2, (pA.Y + center.Y) / 2, 0));
            riskWaypoints.Add(center);
            riskWaypoints.Add(new TileCoord((pB.X + center.X) / 2, (pB.Y + center.Y) / 2, 0));
        }

        return waypoints;
    }

    private static void CarveLoopCorridorSegment(
        WorldGenPipelineContext ctx,
        TileCoord a,
        TileCoord b,
        BiomeSpecDefinition bSpec,
        TileSemanticFlags loopFlag,
        int halfWidth,
        WorldRect2D? regionFilter)
    {
        var steps = Math.Max(1, Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)));
        var prevCx = a.X;
        var prevCy = a.Y;
        for (var s = 0; s <= steps; s++)
        {
            var cx = a.X + (int)Math.Round((b.X - a.X) * (s / (double)steps));
            var cy = a.Y + (int)Math.Round((b.Y - a.Y) * (s / (double)steps));

            // Garante pontes estritamente 4-conexas sobre corpos d'água reais (jamais tábua avulsa em poça minúscula!)
            if (cx != prevCx && cy != prevCy && ctx.InBounds2D(cx, prevCy))
            {
                var (bix, biy) = ctx.ToIndex(cx, prevCy);
                var bc = new TileCoord(cx, prevCy, 0);
                var bcur = ctx.Grid.GetRichCell(bc);
                if (!bcur.IsInsideStructure && ctx.SurfaceTopZ[bix, biy] == 0 &&
                    bcur.Ground is not (TerrainTileKind.CobbleRoad or TerrainTileKind.Road or TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone) &&
                    IsRealLiquidBody(ctx, cx, prevCy, minTiles: 10))
                {
                    var bg = bcur.Ground == TerrainTileKind.Lava ? TerrainTileKind.BridgeStone : TerrainTileKind.BridgeWood;
                    SetCellRespectingLock(ctx, bc, bcur with
                    {
                        Ground = bg,
                        Biome = ctx.SurfaceBiome[bix, biy],
                        Prop = TilePropKind.None,
                        SemanticFlags = bcur.SemanticFlags | loopFlag | TileSemanticFlags.BridgeSpan
                    }, regionFilter);
                }
            }
            prevCx = cx;
            prevCy = cy;

            for (var dy = -halfWidth; dy <= halfWidth; dy++)
            {
                for (var dx = -halfWidth; dx <= halfWidth; dx++)
                {
                    var wx = cx + dx;
                    var wy = cy + dy;
                    if (!ctx.InBounds2D(wx, wy)) continue;
                    var (ix, iy) = ctx.ToIndex(wx, wy);
                    if (ctx.SurfaceTopZ[ix, iy] > 0) continue;

                    var c = new TileCoord(wx, wy, 0);
                    var cur = ctx.Grid.GetRichCell(c);
                    if (cur.IsInsideStructure || WorldCoherenceValidator.IsRamp(cur.Ground) ||
                        cur.Ground is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown
                            or TerrainTileKind.CobbleRoad or TerrainTileKind.Road or TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone)
                    {
                        continue;
                    }

                    var isWater = IsLiquidTileRaw(ctx, wx, wy);
                    if (isWater)
                    {
                        var isRealWater = IsRealLiquidBody(ctx, wx, wy, minTiles: 10);
                        if (isRealWater)
                        {
                            if (Math.Abs(dx) > 0 || Math.Abs(dy) > 0)
                                continue; // Sobre rios/lagos reais, ponte estreita de 1 SQM deixando água visível dos dois lados!
                            var bg = cur.Ground == TerrainTileKind.Lava ? TerrainTileKind.BridgeStone : TerrainTileKind.BridgeWood;
                            SetCellRespectingLock(ctx, c, cur with
                            {
                                Ground = bg,
                                Biome = ctx.SurfaceBiome[ix, iy],
                                Prop = TilePropKind.None,
                                SemanticFlags = cur.SemanticFlags | loopFlag | TileSemanticFlags.BridgeSpan
                            }, regionFilter);
                            continue;
                        }
                        // Poça minúscula (< 10 tiles): aterra para a trilha da hunt sem tábua avulsa!
                        ctx.IsWaterMask[ix, iy] = false;
                    }

                    var ground = (Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1) ? bSpec.SecondaryGround : bSpec.PrimaryGround;
                    SetCellRespectingLock(ctx, c, cur with
                    {
                        Ground = ground,
                        Biome = ctx.SurfaceBiome[ix, iy],
                        Prop = TilePropKind.None,
                        SemanticFlags = cur.SemanticFlags | loopFlag
                    }, regionFilter);
                }
            }
        }
    }

    private static void StampSafeRestPocket(
        WorldGenPipelineContext ctx,
        TileCoord center,
        TileCoord loopAnchor,
        BiomeSpecDefinition bSpec,
        WorldRect2D? regionFilter)
    {
        // Limpa e nivela margem de respiro externa de 1 tile ao redor do abrigo para evitar cortes bruscos com água/pântano!
        for (var dy = -3; dy <= 3; dy++)
        {
            for (var dx = -3; dx <= 3; dx++)
            {
                var wx = center.X + dx;
                var wy = center.Y + dy;
                if (!ctx.InBounds2D(wx, wy)) continue;
                var (ix, iy) = ctx.ToIndex(wx, wy);
                ctx.IsWaterMask[ix, iy] = false;
                ctx.SurfaceTopZ[ix, iy] = 0;
                ClearUpperTerrainAbove(ctx, wx, wy, 1, regionFilter);
                if (Math.Abs(dx) == 3 || Math.Abs(dy) == 3)
                {
                    var cur = ctx.Grid.GetRichCell(new TileCoord(wx, wy, 0));
                    if (!cur.IsInsideStructure)
                        SetCellRespectingLock(ctx, new TileCoord(wx, wy, 0), cur with { Ground = bSpec.PrimaryGround, Prop = TilePropKind.None }, regionFilter);
                }
            }
        }

        for (var dy = -2; dy <= 2; dy++)
        {
            for (var dx = -2; dx <= 2; dx++)
            {
                var wx = center.X + dx;
                var wy = center.Y + dy;
                if (!ctx.InBounds2D(wx, wy)) continue;
                var (ix, iy) = ctx.ToIndex(wx, wy);
                ctx.IsWaterMask[ix, iy] = false;
                ctx.SurfaceTopZ[ix, iy] = 0;
                ClearUpperTerrainAbove(ctx, wx, wy, 1, regionFilter);

                var c = new TileCoord(wx, wy, 0);
                var tileBiome = ctx.SurfaceBiome[ix, iy];
                var border = Math.Abs(dx) == 2 || Math.Abs(dy) == 2;
                var door = dx == 2 && dy == 0;
                var flags = TileSemanticFlags.InsideStructure | TileSemanticFlags.SafeRestPocket;

                if (door)
                    SetCellRespectingLock(ctx, c, new RichTileCell(TerrainTileKind.OpenDoor, tileBiome, TilePropKind.None, RichTileCell.PackVariantAndLight(0, 5), flags), regionFilter);
                else if (border)
                    SetCellRespectingLock(ctx, c, new RichTileCell(TerrainTileKind.StoneWall, tileBiome, TilePropKind.None, 0, flags), regionFilter);
                else
                {
                    var prop = (dx == -1 && dy == -1) ? TilePropKind.FlameLamppost
                        : (dx == -1 && dy == 1) ? TilePropKind.Barrel
                        : TilePropKind.None;
                    var light = prop == TilePropKind.FlameLamppost ? 5 : 0;
                    SetCellRespectingLock(ctx, c, new RichTileCell(TerrainTileKind.WoodFloor, tileBiome, prop, RichTileCell.PackVariantAndLight(0, light), flags), regionFilter);
                }
            }
        }
        CarveLoopCorridorSegment(ctx, new TileCoord(center.X + 3, center.Y, 0), loopAnchor, bSpec, TileSemanticFlags.HuntMainLoop, halfWidth: 0, regionFilter);
    }

    private static List<string> PickMonstersForHunt(
        ImmutableWorldContent content,
        BiomeSpecDefinition bSpec,
        int targetLevel,
        HuntRewardFocusKind focus)
    {
        var validNative = bSpec.NativeMonsterIds
            .Where(id => content.Monsters.TryGetValue(id, out var m) && !m.IsBoss)
            .ToList();

        var candidates = content.Monsters.Values
            .Where(m => !m.IsBoss && Math.Abs(m.Level - targetLevel) <= 14)
            .ToList();
        if (candidates.Count == 0)
            candidates = content.Monsters.Values.Where(m => !m.IsBoss).ToList();

        // Ordena combinando afinidade ecológica ao bioma + aderência ao foco de recompensa (XP vs Ouro vs Loot)!
        double ScoreMonster(MonsterTemplateDefinition m)
        {
            var ecoBonus = validNative.Contains(m.Id) ? 2.2 : 1.0;
            var lvlFit = 1.0 / (1.0 + (Math.Abs(m.Level - targetLevel) * 0.12));
            var avgGold = 0.5 * (m.MinGoldDrop + m.MaxGoldDrop);
            var lootScore = m.LootTable?.Sum(l => l.DropChance * (content.Items.GetValueOrDefault(l.ItemTemplateId)?.BaseGoldValue ?? 40)) ?? 0.0;
            var xpPerHp = (25.0 + (m.Level * 20.0)) / Math.Max(80.0, m.MaxHp);

            var focusMetric = focus switch
            {
                HuntRewardFocusKind.Xp => xpPerHp * 180.0,
                HuntRewardFocusKind.Gold => avgGold / Math.Max(1.0, m.Level * 1.5),
                HuntRewardFocusKind.Loot => lootScore / Math.Max(10.0, m.Level * 8.0),
                _ => (xpPerHp * 90.0) + (lootScore / Math.Max(10.0, m.Level * 12.0))
            };
            return ecoBonus * lvlFit * (1.0 + focusMetric);
        }

        return candidates
            .OrderByDescending(ScoreMonster)
            .ThenBy(m => m.Id, StringComparer.Ordinal)
            .Take(2)
            .Select(m => m.Id)
            .ToList();
    }

    private static string PickEliteMonsterNearLevel(ImmutableWorldContent content, BiomeSpecDefinition bSpec, int level)
    {
        return content.Monsters.Values
            .Where(m => !m.IsBoss)
            .OrderBy(m => Math.Abs(m.Level - level) - (bSpec.NativeMonsterIds.Contains(m.Id) ? 4 : 0))
            .First().Id;
    }

    private static string PickBossForLevel(ImmutableWorldContent content, int level)
    {
        return content.Monsters.Values
            .Where(m => m.IsBoss)
            .OrderBy(m => Math.Abs(m.Level - level))
            .First().Id;
    }

    private static double EstimateMonsterKillSecondsAtTargetLevel(ImmutableWorldContent content, string monsterId, int targetLevel)
    {
        if (!content.Monsters.TryGetValue(monsterId, out var m))
            return 14.0;
        var expectedPlayerDps = 22.0 + (targetLevel * 4.8);
        return Math.Clamp((m.MaxHp / expectedPlayerDps) + 3.2, 6.5, 28.0);
    }

    // =========================================================================
    // CAMADA 7 — DUNGEONS MULTI-ANDAR (ATÉ Z=-6), VILAS P/M/G, RUÍNAS E SEGREDOS
    // =========================================================================
    private static void RunLayer07_DungeonsVillagesRuins(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        if (regionFilter is null)
        {
            ctx.Document.Dungeons.Clear();
            ctx.Document.RuinsAndVillages.Clear();
            ctx.Document.Secrets.Clear();
        }

        var rng = ctx.CreateLayerRng(WorldGenLayerId.DungeonsVillagesAndRuins);
        var biomeSpecs = ctx.Content.WorldGenV2.Biomes.ToDictionary(b => b.Biome);
        var dungeonCount = ctx.IsPlayableSliceMode ? 1 : Math.Max(4, ctx.Content.WorldGenV2.Rules.OpenWorldDungeonCount);

        string[] dungeonKeys = ["iron_crypt_key", "sunken_bronze_key", "desert_scarab_key", "glacial_rune_key", "obsidian_caldera_key", "iron_crypt_key"];
        int[] dungeonLevels = [12, 24, 36, 50, 66, 80];
        int[] dungeonFloors = ctx.IsPlayableSliceMode ? [3] : [3, 4, 4, 5, 6, 6]; // Chega até Z = -6!

        var usedSites = ctx.Document.Cities.Select(c => c.TempleSpawn)
            .Concat(ctx.Document.Hunts.Select(h => h.EntranceTile))
            .ToList();

        for (var d = 0; d < dungeonCount; d++)
        {
            var angle = ((d + 0.5) * Math.PI * 2.0 / dungeonCount) + 0.35;
            var dist = ctx.IsPlayableSliceMode ? 62 : (75 + (d * 26));
            var rawX = (int)Math.Round(Math.Cos(angle) * Math.Min(ctx.HalfExtent - 28, dist));
            var rawY = (int)Math.Round(Math.Sin(angle) * Math.Min(ctx.HalfExtent - 28, dist));
            var entSite = FindFlatDrySiteNear(ctx, rawX, rawY, radius: 10, minDistanceToExistingCities: 46);
            usedSites.Add(entSite);

            var (ix, iy) = ctx.ToIndex(entSite.X, entSite.Y);
            var biome = ctx.SurfaceBiome[ix, iy];
            var bSpec = biomeSpecs[biome];
            var recLevel = dungeonLevels[Math.Min(d, dungeonLevels.Length - 1)];
            var floors = dungeonFloors[Math.Min(d, dungeonFloors.Length - 1)];
            var keyId = dungeonKeys[d % dungeonKeys.Length];

            StampCompleteMultiFloorDungeon(ctx, $"dungeon_v2_{d + 1:D2}", biome, bSpec, entSite, floors, recLevel, keyId, regionFilter);
        }

        // Vilas de Monstros (Pequenas, Médias e Grandes) + Ruínas Narrativas + Segredos com Pista (Pá / Corda)
        var prefabCategories = ctx.IsPlayableSliceMode
            ? new[] { PrefabCategoryKind.NarrativeRuin, PrefabCategoryKind.MonsterVillageSmall }
            : new[]
            {
                PrefabCategoryKind.NarrativeRuin,
                PrefabCategoryKind.NarrativeRuin,
                PrefabCategoryKind.NarrativeRuin,
                PrefabCategoryKind.MonsterVillageSmall,
                PrefabCategoryKind.MonsterVillageSmall,
                PrefabCategoryKind.MonsterVillageMedium,
                PrefabCategoryKind.MonsterVillageMedium,
                PrefabCategoryKind.MonsterVillageLarge
            };

        for (var sIdx = 0; sIdx < prefabCategories.Length; sIdx++)
        {
            var cat = prefabCategories[sIdx];
            var prefab = ctx.Content.WorldGenV2.Prefabs.FirstOrDefault(p => p.Category == cat);
            if (prefab is null) continue;

            var ang = rng.NextDouble01() * Math.PI * 2.0;
            var dist = ctx.IsPlayableSliceMode ? 52 : (64 + (int)(rng.NextDouble01() * (ctx.HalfExtent - 92)));
            var site = FindFlatDrySiteNear(
                ctx,
                (int)Math.Round(Math.Cos(ang) * dist),
                (int)Math.Round(Math.Sin(ang) * dist),
                radius: 10,
                minDistanceToExistingCities: 44);
            if (usedSites.Any(u => u.ChebyshevDistance2D(site) < 24) ||
                RectOverlapsRoadOrBridge(ctx, site.X - 8, site.Y - 7, site.X + 8, site.Y + 7))
                continue;
            usedSites.Add(site);

            var (six, siy) = ctx.ToIndex(site.X, site.Y);
            var biome = ctx.SurfaceBiome[six, siy];
            StampAsciiPrefabOnSurface(ctx, prefab, site, biome, biomeSpecs[biome], regionFilter);

            var kindTag = cat switch
            {
                PrefabCategoryKind.MonsterVillageSmall => "VillageSmall",
                PrefabCategoryKind.MonsterVillageMedium => "VillageMedium",
                PrefabCategoryKind.MonsterVillageLarge => "VillageLarge",
                _ => "Ruin"
            };
            ctx.Document.RuinsAndVillages.Add(new BakedRuinOrVillageSpec(
                $"site_{sIdx + 1:D2}_{kindTag.ToLowerInvariant()}",
                kindTag,
                prefab.Title,
                prefab.EnvironmentalStory,
                biome,
                site,
                TargetLevel: 8 + (sIdx * 9)));
        }

        // Segredos com pista clara: Montículo de Pá (ShovelMound cercado de pedras) -> Gruta secreta Z=-1 com Baú e Ponto de Corda (RopeSpotUp) de volta!
        var secretCount = ctx.IsPlayableSliceMode ? 1 : 4;
        for (var sec = 0; sec < secretCount; sec++)
        {
            var sx = ctx.IsPlayableSliceMode ? -42 : (-95 + (sec * 65));
            var sy = ctx.IsPlayableSliceMode ? 36 : (55 - ((sec & 1) * 95));
            var sSite = FindFlatDrySiteNear(ctx, sx, sy, radius: 5, minDistanceToExistingCities: 38);
            StampShovelAndRopeSecretGrotto(ctx, $"secret_grotto_{sec + 1:D2}", sSite, regionFilter);
        }
    }

    private static void StampCompleteMultiFloorDungeon(
        WorldGenPipelineContext ctx,
        string dungeonId,
        BiomeKind biome,
        BiomeSpecDefinition bSpec,
        TileCoord surfaceCenter,
        int floorCount,
        int recLevel,
        string keyItemId,
        WorldRect2D? regionFilter)
    {
        // 1) Estrutura completa de entrada na superfície (Z=0): Portal de Masmorra em pedra escura com colunas, braseiros e estátuas!
        // Evita sobrepor os salões clássicos de Comércio (-74..-44, -9..+9) ou Treino (52..68, -8..+8)
        if ((surfaceCenter.X >= -76 && surfaceCenter.X <= -42 && surfaceCenter.Y >= -12 && surfaceCenter.Y <= 12) ||
            (surfaceCenter.X >= 50 && surfaceCenter.X <= 70 && surfaceCenter.Y >= -12 && surfaceCenter.Y <= 12))
        {
            surfaceCenter = new TileCoord(surfaceCenter.X, surfaceCenter.Y >= 0 ? 22 : -22, 0);
        }
        StampWalledBuilding(ctx, surfaceCenter.X - 4, surfaceCenter.Y - 4, surfaceCenter.X + 4, surfaceCenter.Y + 4, 0,
            TerrainTileKind.DungeonFloor, biome, TilePropKind.None,
            doors: [new(surfaceCenter.X, surfaceCenter.Y + 4, 0)], hasUpperRoof: true, regionFilter);
        foreach (var (ox, oy, prop) in new[]
        {
            (-2, -2, TilePropKind.FlameLamppost), (2, -2, TilePropKind.FlameLamppost),
            (-2, 2, TilePropKind.RuinedPillar), (2, 2, TilePropKind.RuinedPillar),
            (-3, 0, TilePropKind.BonePile), (2, 0, TilePropKind.Crate)
        })
        {
            var pCoord = new TileCoord(surfaceCenter.X + ox, surfaceCenter.Y + oy, 0);
            if (!ctx.InBounds2D(pCoord.X, pCoord.Y)) continue;
            var (pix, piy) = ctx.ToIndex(pCoord.X, pCoord.Y);
            SetCellRespectingLock(ctx, pCoord, new RichTileCell(
                TerrainTileKind.DungeonFloor, ctx.SurfaceBiome[pix, piy], prop,
                prop == TilePropKind.FlameLamppost ? RichTileCell.PackVariantAndLight(0, 6) : (byte)0,
                TileSemanticFlags.InsideStructure), regionFilter);
        }

        var surfaceReturnTile = new TileCoord(surfaceCenter.X, surfaceCenter.Y + 5, 0);
        if (ctx.Document.Cities.Count > 0)
        {
            var nearestCity = ctx.Document.Cities
                .OrderBy(c => Manhattan(c.TempleSpawn, surfaceReturnTile))
                .First();
            CarveOrganicRoadAStar(ctx, PickBestCityGate(nearestCity, surfaceReturnTile), surfaceReturnTile, TerrainTileKind.Dirt, halfWidth: 1, regionFilter, branchToExistingRoad: true);
        }

        var chests = new List<(string, TileCoord, string)>();
        var keyDoors = new List<(string, TileCoord, string)>();
        var trapTiles = new List<TileCoord>();
        TileCoord? miniBossTile = null;
        string? miniBossId = null;

        var stairX = surfaceCenter.X;
        var stairY = surfaceCenter.Y - 1;

        for (var f = 1; f <= floorCount; f++)
        {
            var z = (sbyte)(-f);
            var isFinalFloor = f == floorCount;
            var roomHalfW = isFinalFloor ? 8 : 7;
            var roomHalfH = isFinalFloor ? 7 : 6;

            // Câmara subterrânea irregular/estruturada (limitada <= 22x22 SQMs conforme regra de labirinto limitado)
            StampWalledBuilding(
                ctx,
                stairX - roomHalfW,
                stairY - roomHalfH,
                stairX + roomHalfW,
                stairY + roomHalfH,
                z,
                TerrainTileKind.DungeonFloor,
                biome,
                TilePropKind.None,
                doors: [],
                hasUpperRoof: false,
                regionFilter);

            // Conecta escada do andar superior (z+1) para este andar (z)!
            PlacePairedStairs(ctx, stairX, stairY, lowerZ: z, TerrainTileKind.DungeonFloor, biome, regionFilter);

            if (f == 1)
            {
                // Andar -1 guarda o baú com a chave real necessária no andar abaixo + armadilhas sempre sinalizadas!
                var keyChest = new TileCoord(stairX - 4, stairY - 3, z);
                SetCellRespectingLock(ctx, keyChest, new RichTileCell(
                    TerrainTileKind.DungeonFloor, biome, TilePropKind.TreasureChest, 0, TileSemanticFlags.InsideStructure), regionFilter);
                chests.Add(($"{dungeonId}_chest_key", keyChest, keyItemId));

                var trapPos = new TileCoord(stairX + 2, stairY + 1, z);
                SetCellRespectingLock(ctx, trapPos, new RichTileCell(
                    TerrainTileKind.DungeonFloor, biome, TilePropKind.SpikeTrapAnimated, 0, TileSemanticFlags.InsideStructure), regionFilter);
                trapTiles.Add(trapPos);
            }
            else if (f == 2 && !isFinalFloor)
            {
                // Sala de Mini-Boss + divisória interna com porta de chave real!
                for (var wy = stairY - roomHalfH + 1; wy <= stairY + roomHalfH - 1; wy++)
                {
                    var wallC = new TileCoord(stairX + 2, wy, z);
                    if (wy == stairY)
                    {
                        SetCellRespectingLock(ctx, wallC, new RichTileCell(
                            TerrainTileKind.ClosedDoor, biome, TilePropKind.None, 0, TileSemanticFlags.InsideStructure), regionFilter);
                        keyDoors.Add(($"{dungeonId}_door_f2", wallC, keyItemId));
                    }
                    else
                    {
                        SetCellRespectingLock(ctx, wallC, new RichTileCell(
                            TerrainTileKind.StoneWall, biome, TilePropKind.None, 0, TileSemanticFlags.InsideStructure), regionFilter);
                    }
                }

                miniBossTile = new TileCoord(stairX + 5, stairY, z);
                miniBossId = PickEliteMonsterNearLevel(ctx.Content, bSpec, recLevel + 4);
                ctx.Document.Spawns.Add(new BakedMonsterSpawnPoint($"{dungeonId}_miniboss", miniBossId, miniBossTile.Value, RespawnTicks: 6000));
            }

            if (!isFinalFloor)
            {
                // Próxima descida deslocada organicamente dentro da sala
                stairX += (f % 2 == 1) ? 4 : -3;
                stairY += (f % 2 == 1) ? 2 : -2;
            }
            else
            {
                // Arena Final do Boss Obrigatório: 4 pilares táticos consistentes, braseiros acesos, altar, ossos, baú e Atalho Pós-Boss!
                var bossCenter = new TileCoord(stairX + 3, stairY, z);
                (int Px, int Py)[] pillars = [(stairX + 1, stairY - 3), (stairX + 5, stairY - 3), (stairX + 1, stairY + 3), (stairX + 5, stairY + 3)];
                foreach (var (px, py) in pillars)
                {
                    SetCellRespectingLock(ctx, new TileCoord(px, py, z), new RichTileCell(
                        TerrainTileKind.DungeonFloor, biome, TilePropKind.RuinedPillar, 0, TileSemanticFlags.InsideStructure), regionFilter);
                }

                // Braseiros acesos (afastados da parede leste!) e narrativa visual de batalha na arena do boss!
                foreach (var (bx, by, prop) in new[]
                {
                    (stairX - 3, stairY - 4, TilePropKind.FlameLamppost),
                    (stairX + 3, stairY - 5, TilePropKind.FlameLamppost),
                    (stairX + 5, stairY - 4, TilePropKind.FlameLamppost),
                    (stairX - 3, stairY + 4, TilePropKind.FlameLamppost),
                    (stairX + 3, stairY + 5, TilePropKind.FlameLamppost),
                    (stairX + 3, stairY - 4, TilePropKind.SkullTotem),
                    (stairX - 1, stairY + 3, TilePropKind.BonePile),
                    (stairX + 5, stairY + 1, TilePropKind.BonePile)
                })
                {
                    var light = prop == TilePropKind.FlameLamppost ? 6 : 0;
                    SetCellRespectingLock(ctx, new TileCoord(bx, by, z), new RichTileCell(
                        TerrainTileKind.DungeonFloor, biome, prop, RichTileCell.PackVariantAndLight(0, light), TileSemanticFlags.InsideStructure), regionFilter);
                }

                var finalChest = new TileCoord(stairX + 6, stairY - 4, z);
                SetCellRespectingLock(ctx, finalChest, new RichTileCell(
                    TerrainTileKind.DungeonFloor, biome, TilePropKind.TreasureChest, 0, TileSemanticFlags.InsideStructure), regionFilter);
                chests.Add(($"{dungeonId}_chest_boss", finalChest, "vital_elixir_flask"));

                var exitShortcut = new TileCoord(stairX + 6, stairY + 4, z);
                SetCellRespectingLock(ctx, exitShortcut, new RichTileCell(
                    TerrainTileKind.DungeonFloor, biome, TilePropKind.DungeonShortcutPortal,
                    RichTileCell.PackVariantAndLight(0, 6), TileSemanticFlags.InsideStructure), regionFilter);

                var finalBossId = PickBossForLevel(ctx.Content, recLevel);
                ctx.Document.Spawns.Add(new BakedMonsterSpawnPoint($"{dungeonId}_finalboss", finalBossId, bossCenter, RespawnTicks: 18000));

                ctx.Document.Dungeons.Add(new BakedDungeonSpec(
                    dungeonId,
                    $"Masmorra de {ctx.Content.Glossary.Resolve(bSpec.NameKey)}",
                    biome,
                    recLevel,
                    new TileCoord(surfaceCenter.X, surfaceCenter.Y + 4, 0),
                    floorCount,
                    miniBossTile,
                    miniBossId,
                    bossCenter,
                    finalBossId,
                    exitShortcut,
                    surfaceReturnTile,
                    chests,
                    keyDoors,
                    trapTiles));
            }
        }
    }

    private static void StampAsciiPrefabOnSurface(
        WorldGenPipelineContext ctx,
        WorldPrefabPieceDefinition prefab,
        TileCoord center,
        BiomeKind biome,
        BiomeSpecDefinition bSpec,
        WorldRect2D? regionFilter)
    {
        var rows = prefab.AsciiRows;
        var ph = rows.Count;
        var pw = rows.Max(r => r.Length);
        var ox = center.X - (pw / 2);
        var oy = center.Y - (ph / 2);

        for (var ry = 0; ry < ph; ry++)
        {
            var row = rows[ry];
            for (var rx = 0; rx < row.Length; rx++)
            {
                var ch = row[rx];
                if (ch == '.')
                    continue;

                var wx = ox + rx;
                var wy = oy + ry;
                if (!ctx.InBounds2D(wx, wy)) continue;
                var (ix, iy) = ctx.ToIndex(wx, wy);
                ctx.IsWaterMask[ix, iy] = false;
                ctx.SurfaceTopZ[ix, iy] = 0;
                ClearUpperTerrainAbove(ctx, wx, wy, 1, regionFilter);

                var c = new TileCoord(wx, wy, 0);
                var tileBiome = ctx.SurfaceBiome[ix, iy];
                var flags = TileSemanticFlags.InsideStructure;
                // Infere piso coerente dos vizinhos da peça (evita buracos marrons de terra sob móveis dentro de casas!)
                var roomFloor = InferPrefabCellFloor(rows, rx, ry, bSpec.SecondaryGround);
                var cell = ch switch
                {
                    '#' => new RichTileCell(TerrainTileKind.StoneWall, tileBiome, TilePropKind.None, 0, flags),
                    'W' => new RichTileCell(bSpec.SecondaryGround, tileBiome, TilePropKind.WoodWall, 0, flags),
                    '+' => new RichTileCell(TerrainTileKind.OpenDoor, tileBiome, TilePropKind.None, RichTileCell.PackVariantAndLight(0, 4), flags),
                    '_' => new RichTileCell(TerrainTileKind.WoodFloor, tileBiome, TilePropKind.None, 0, flags | TileSemanticFlags.RoofCovered),
                    'd' => new RichTileCell(TerrainTileKind.DungeonFloor, tileBiome, TilePropKind.None, 0, flags),
                    '=' => new RichTileCell(TerrainTileKind.BridgeWood, tileBiome, TilePropKind.None, 0, flags | TileSemanticFlags.BridgeSpan),
                    'w' => new RichTileCell(TerrainTileKind.Water, tileBiome, TilePropKind.None, 0, TileSemanticFlags.None),
                    '~' => new RichTileCell(bSpec.SecondaryGround, tileBiome, TilePropKind.None, 0, flags),
                    'T' => new RichTileCell(roomFloor, tileBiome, TilePropKind.WallTorch, RichTileCell.PackVariantAndLight(0, 5), flags),
                    'L' => new RichTileCell(roomFloor, tileBiome, TilePropKind.FlameLamppost, RichTileCell.PackVariantAndLight(0, 6), flags),
                    'F' => new RichTileCell(bSpec.SecondaryGround, tileBiome, TilePropKind.CampfireLit, RichTileCell.PackVariantAndLight(0, 6), flags),
                    'f' => new RichTileCell(bSpec.SecondaryGround, tileBiome, TilePropKind.CampfireUnlit, 0, flags),
                    'C' => new RichTileCell(roomFloor, tileBiome, TilePropKind.TreasureChest, 0, flags),
                    'b' => new RichTileCell(TerrainTileKind.WoodFloor, tileBiome, TilePropKind.IndoorBed, 0, flags),
                    't' => new RichTileCell(roomFloor, tileBiome, TilePropKind.IndoorTable, 0, flags),
                    'k' => new RichTileCell(roomFloor, tileBiome, TilePropKind.Barrel, 0, flags),
                    'r' => new RichTileCell(roomFloor, tileBiome, TilePropKind.Crate, 0, flags),
                    'P' => new RichTileCell(roomFloor, tileBiome, TilePropKind.RuinedPillar, 0, flags),
                    'R' => new RichTileCell(TerrainTileKind.Dirt, tileBiome, TilePropKind.Boulder, 0, flags),
                    'K' => new RichTileCell(bSpec.SecondaryGround, tileBiome, TilePropKind.SkullTotem, 0, flags),
                    'V' => new RichTileCell(TerrainTileKind.Water, tileBiome, TilePropKind.BoatHull, 0, TileSemanticFlags.BridgeSpan),
                    'B' => new RichTileCell(roomFloor, tileBiome, TilePropKind.BonePile, 0, flags),
                    'M' => new RichTileCell(roomFloor, tileBiome, TilePropKind.LandmarkMonument, RichTileCell.PackVariantAndLight(0, 4), flags),
                    'S' => new RichTileCell(bSpec.SecondaryGround, tileBiome, TilePropKind.Signpost, 0, flags),
                    _ => new RichTileCell(bSpec.SecondaryGround, tileBiome, TilePropKind.None, 0, flags)
                };
                SetCellRespectingLock(ctx, c, cell, regionFilter);
            }
        }
    }

    public static TerrainTileKind InferPrefabCellFloor(IReadOnlyList<string> rows, int rx, int ry, TerrainTileKind defaultGround)
    {
        foreach (var (dx, dy) in Cardinal4)
        {
            var ny = ry + dy;
            var nx = rx + dx;
            if ((uint)ny >= (uint)rows.Count || (uint)nx >= (uint)rows[ny].Length) continue;
            var nb = rows[ny][nx];
            if (nb == '_') return TerrainTileKind.WoodFloor;
            if (nb == 'd') return TerrainTileKind.DungeonFloor;
            if (nb == '=') return TerrainTileKind.BridgeWood;
        }
        return defaultGround;
    }

    private static void StampShovelAndRopeSecretGrotto(
        WorldGenPipelineContext ctx,
        string secretId,
        TileCoord surfaceTile,
        WorldRect2D? regionFilter)
    {
        if (!ctx.InBounds2D(surfaceTile.X, surfaceTile.Y))
            return;
        var (ix, iy) = ctx.ToIndex(surfaceTile.X, surfaceTile.Y);
        var biome = ctx.SurfaceBiome[ix, iy];

        // Pista clara na superfície: terra remexida + pedras ao redor de um ShovelMound (ou CaveHoleDown cercado de sinais naturais!)
        for (var dy = -2; dy <= 2; dy++)
        {
            for (var dx = -2; dx <= 2; dx++)
            {
                var c = new TileCoord(surfaceTile.X + dx, surfaceTile.Y + dy, 0);
                if (!ctx.InBounds2D(c.X, c.Y)) continue;
                var cur = ctx.Grid.GetRichCell(c);
                if (cur.IsInsideStructure || (cur.SemanticFlags & TileSemanticFlags.RoadCorridor) != 0)
                    continue;

                var isClueRock = (Math.Abs(dx) == 1 && Math.Abs(dy) == 1);
                SetCellRespectingLock(ctx, c, cur with
                {
                    Ground = TerrainTileKind.Dirt,
                    Prop = (dx == 0 && dy == 0) ? TilePropKind.ShovelMound : (isClueRock ? TilePropKind.TalusRocks : TilePropKind.None),
                    SemanticFlags = cur.SemanticFlags | TileSemanticFlags.SecretClue
                }, regionFilter);
            }
        }

        // Gruta secreta real em Z = -1 logo abaixo, com RopeSpotUp exatamente em (surfaceTile.X, surfaceTile.Y, -1) para retorno!
        StampWalledBuilding(ctx, surfaceTile.X - 3, surfaceTile.Y - 3, surfaceTile.X + 3, surfaceTile.Y + 3, -1,
            TerrainTileKind.CaveFloor, biome, TilePropKind.None, doors: [], hasUpperRoof: false, regionFilter);
        var ropeTile = new TileCoord(surfaceTile.X, surfaceTile.Y, -1);
        SetCellRespectingLock(ctx, ropeTile, new RichTileCell(
            TerrainTileKind.RopeSpotUp, biome, TilePropKind.None, RichTileCell.PackVariantAndLight(0, 4),
            TileSemanticFlags.InsideStructure | TileSemanticFlags.SecretClue), regionFilter);
        SetCellRespectingLock(ctx, new TileCoord(surfaceTile.X + 2, surfaceTile.Y, -1), new RichTileCell(
            TerrainTileKind.CaveFloor, biome, TilePropKind.TreasureChest, 0, TileSemanticFlags.InsideStructure), regionFilter);

        ctx.Document.Secrets.Add(new BakedSecretSpec(
            secretId,
            "ShovelMound",
            surfaceTile,
            ropeTile,
            "Monte de terra fofa emoldurado por quatro pedras simetricas (use Pa para abrir e Corda para voltar)."));
    }

    // =========================================================================
    // CAMADA 8 — DECORAÇÃO CAUSAL AGRUPADA COM >= 56% DE RESPIRO VAZIO
    // =========================================================================
    private static void RunLayer08_CausalDecoration(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        var h = ctx.HalfExtent;
        var seed = (int)(ctx.Seed & 0x7FFFFFFF) ^ 0x4488CC11;
        var biomeSpecs = ctx.Content.WorldGenV2.Biomes.ToDictionary(b => b.Biome);

        for (var wy = -h + 2; wy <= h - 2; wy++)
        {
            for (var wx = -h + 2; wx <= h - 2; wx++)
            {
                if (regionFilter is not null && !regionFilter.Contains(wx, wy))
                    continue;

                var (ix, iy) = ctx.ToIndex(wx, wy);
                var z = ctx.SurfaceTopZ[ix, iy];
                var coord = new TileCoord(wx, wy, z);
                var cell = ctx.Grid.GetRichCell(coord);

                // Nunca decora em cima de água, estruturas, estradas, pontes, rampas, escadas ou trilhas de hunt!
                if (cell.Prop != TilePropKind.None ||
                    cell.IsInsideStructure ||
                    (cell.SemanticFlags & (TileSemanticFlags.RoadCorridor | TileSemanticFlags.BridgeSpan | TileSemanticFlags.HuntMainLoop | TileSemanticFlags.HuntRiskVariant | TileSemanticFlags.SecretClue)) != 0 ||
                    !WorldGrid3D.FlagsForTerrain(cell.Ground).HasFlag(TileCollisionFlags.Walkable) ||
                    WorldCoherenceValidator.IsRamp(cell.Ground) ||
                    cell.Ground is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp)
                {
                    continue;
                }

                var bSpec = biomeSpecs[cell.Biome];
                var clusterNoise = Fbm2D(wx * 0.13f, wy * 0.13f, seed, 2);
                var fineHash = (uint)((wx * 73856093) ^ (wy * 19349663) ^ seed);

                // Causa 1: Margem d'água natural (<= 2 SQMs de líquido, JAMAIS em pedra/calçada/estrada/cidade!) -> Juncos orgânicos esparsos!
                if (z == 0 &&
                    cell.Ground is TerrainTileKind.Grass or TerrainTileKind.DarkGrass or TerrainTileKind.JungleGrass or TerrainTileKind.SwampMud or TerrainTileKind.Sand or TerrainTileKind.Dirt &&
                    (cell.SemanticFlags & TileSemanticFlags.StarterSafeRegion) == 0 &&
                    HasLiquidWithinRadius(ctx, wx, wy, 2))
                {
                    if (clusterNoise > 0.64f && (fineHash % 5) == 0)
                        SetCellRespectingLock(ctx, coord, cell with { Prop = TilePropKind.SwayingReeds }, regionFilter);
                    continue;
                }

                // Causa 2: Pé de montanha (Z=0 encostado em Z>=1, nunca em piso urbano) -> Talus / pedregulhos agrupados!
                if (z == 0 &&
                    !AutotileBorderResolver.IsArchitecturalSurface(cell.Ground) &&
                    cell.Ground is not (TerrainTileKind.CobbleRoad or TerrainTileKind.Road) &&
                    HasMountainBaseNeighbor(ctx, wx, wy))
                {
                    if ((fineHash % 5) == 0)
                    {
                        var rockProp = (fineHash & 8) == 0 ? TilePropKind.Boulder : TilePropKind.TalusRocks;
                        if (CanPlaceBlockingPropSafely(ctx, coord))
                            SetCellRespectingLock(ctx, coord, cell with { Prop = rockProp }, regionFilter);
                    }
                    continue;
                }

                // Causa 3: Clusters naturais de flora e rochas típicas do bioma (nunca em calçada/estrada; densidade ecológica própria!)
                var floraThreshold = cell.Biome switch
                {
                    BiomeKind.Jungle => 0.50f,
                    BiomeKind.Forest or BiomeKind.Swamp => 0.56f,
                    BiomeKind.Snow or BiomeKind.VolcanicLands or BiomeKind.DeadLands or BiomeKind.Desert or BiomeKind.Mountains => 0.54f,
                    _ => 0.62f
                };
                var floraMod = cell.Biome is BiomeKind.Jungle or BiomeKind.Swamp or BiomeKind.Desert or BiomeKind.Snow ? 4u : 5u;
                if (!AutotileBorderResolver.IsArchitecturalSurface(cell.Ground) &&
                    cell.Ground is not (TerrainTileKind.CobbleRoad or TerrainTileKind.Road) &&
                    clusterNoise > floraThreshold && bSpec.TreeAndFloraProps.Count > 0 && (fineHash % floraMod) == 0)
                {
                    var chosenFlora = bSpec.TreeAndFloraProps[(int)((fineHash >> 4) % (uint)bSpec.TreeAndFloraProps.Count)];
                    if (chosenFlora is TilePropKind.Bush or TilePropKind.SwayingReeds || CanPlaceBlockingPropSafely(ctx, coord))
                        SetCellRespectingLock(ctx, coord, cell with { Prop = chosenFlora }, regionFilter);
                }
                else if (!AutotileBorderResolver.IsArchitecturalSurface(cell.Ground) &&
                         cell.Ground is not (TerrainTileKind.CobbleRoad or TerrainTileKind.Road) &&
                         bSpec.RockAndHazardProps.Count > 0 && clusterNoise < 0.36f && (fineHash % 13) == 0)
                {
                    var chosenRock = bSpec.RockAndHazardProps[(int)((fineHash >> 5) % (uint)bSpec.RockAndHazardProps.Count)];
                    if (chosenRock is TilePropKind.BonePile or TilePropKind.TalusRocks || CanPlaceBlockingPropSafely(ctx, coord))
                        SetCellRespectingLock(ctx, coord, cell with { Prop = chosenRock }, regionFilter);
                }
            }
        }
    }

    private static bool HasLiquidWithinRadius(WorldGenPipelineContext ctx, int wx, int wy, int r)
    {
        for (var dy = -r; dy <= r; dy++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                if (!ctx.InBounds2D(wx + dx, wy + dy)) continue;
                var (ix, iy) = ctx.ToIndex(wx + dx, wy + dy);
                if (ctx.IsWaterMask[ix, iy] || ctx.IsRiverMask[ix, iy])
                    return true;
            }
        }
        return false;
    }

    private static bool HasMountainBaseNeighbor(WorldGenPipelineContext ctx, int wx, int wy)
    {
        foreach (var (dx, dy) in Neighbor8)
        {
            if (!ctx.InBounds2D(wx + dx, wy + dy)) continue;
            var (ix, iy) = ctx.ToIndex(wx + dx, wy + dy);
            if (ctx.SurfaceTopZ[ix, iy] >= 1)
                return true;
        }
        return false;
    }

    private static bool CanPlaceBlockingPropSafely(WorldGenPipelineContext ctx, TileCoord coord)
    {
        // Só permite árvore/pedra bloqueante se todos os 8 vizinhos permanecerem livres de paredes/bloqueios (jamais fecha gargalo!)
        foreach (var (dx, dy) in Neighbor8)
        {
            var nc = new TileCoord(coord.X + dx, coord.Y + dy, coord.Z);
            if (!ctx.Grid.IsWalkableTerrain(nc))
                return false;
        }
        return true;
    }

    // =========================================================================
    // CAMADA 9 — POPULAÇÃO ECOLÓGICA FORA DAS HUNTS & NPCS UTILITY-AI
    // =========================================================================
    private static void RunLayer09_PopulationAndNpcs(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        if (regionFilter is null)
        {
            ctx.Document.Spawns.RemoveAll(s => s.OwningHuntId is null && !s.SpawnId.Contains("boss", StringComparison.Ordinal));
            ctx.Document.SimulatedNpcs.Clear();
        }

        var rng = ctx.CreateLayerRng(WorldGenLayerId.PopulationNpcsAndEvents);
        var h = ctx.HalfExtent;
        var rules = ctx.Content.WorldGenV2.Rules;
        var biomeSpecs = ctx.Content.WorldGenV2.Biomes.ToDictionary(b => b.Biome);

        // 1. Fauna esparsa fora das hunts (15-20% da densidade, nunca dentro de cidades nem no raio seguro imediato do templo!)
        var wildernessCount = ctx.IsPlayableSliceMode ? 12 : 68;
        for (var i = 0; i < wildernessCount; i++)
        {
            var wx = rng.NextInt(-h + 12, h - 11);
            var wy = rng.NextInt(-h + 12, h - 11);
            var c = new TileCoord(wx, wy, 0);
            if (!ctx.Grid.IsWalkableTerrain(c)) continue;
            var cell = ctx.Grid.GetRichCell(c);
            if (cell.IsInsideStructure || (cell.SemanticFlags & (TileSemanticFlags.StarterSafeRegion | TileSemanticFlags.HuntMainLoop)) != 0)
                continue;
            if (ctx.Document.Cities.Any(city => city.Bounds.Contains(wx, wy)))
                continue;

            var bSpec = biomeSpecs[cell.Biome];
            var monId = bSpec.NativeMonsterIds.FirstOrDefault(ctx.Content.Monsters.ContainsKey) ?? "feral_stalker";
            ctx.Document.Spawns.Add(new BakedMonsterSpawnPoint($"wild_sp_{i + 1:D3}", monId, c, RespawnTicks: 3600));
        }

        // 2. NPCs "Players Simulados" (Caçadores, Comerciantes Ambulantes com rumores e Hostis fora da zona inicial!)
        var npcCount = ctx.IsPlayableSliceMode ? 6 : rules.SimulatedNpcCount;
        string[] hunterNames = ["Kaelen", "Lyra", "Thorne", "Vesper", "Darian", "Sylvi", "Garrick", "Mira"];
        string[] merchantNames = ["Mercador Brom", "Mercadora Talia", "Caixeiro Orin", "Mercadora Senna"];
        string[] renegadeNames = ["Renegado Vane", "Saqueadora Nyx", "Exilado Rorke", "Cacador Sombrio"];
        SimulatedNpcPersonality[] personalities =
        [
            SimulatedNpcPersonality.Cautious,
            SimulatedNpcPersonality.Greedy,
            SimulatedNpcPersonality.Aggressive,
            SimulatedNpcPersonality.Helpful
        ];

        for (var n = 0; n < npcCount; n++)
        {
            var archetype = (n % 3) switch
            {
                0 => SimulatedNpcArchetype.Hunter,
                1 => SimulatedNpcArchetype.WanderingMerchant,
                _ => SimulatedNpcArchetype.HostileRenegade
            };
            var personality = personalities[n % personalities.Length];

            // Hostis NUNCA nascem nem patrulham dentro de cidades ou do raio seguro inicial (StarterSafeRadiusSqm)!
            TileCoord anchor;
            if (archetype == SimulatedNpcArchetype.HostileRenegade)
            {
                var safeMin = Math.Max(rules.StarterSafeRadiusSqm + 14, 56);
                var farHunt = ctx.Document.Hunts
                    .Where(ht => ht.TargetLevel >= 12 && ht.EntranceTile.ChebyshevDistance2D(ctx.Document.StarterTempleSpawn) >= safeMin)
                    .Skip(n % Math.Max(1, ctx.Document.Hunts.Count))
                    .FirstOrDefault() ?? ctx.Document.Hunts.Last();
                anchor = new TileCoord(
                    Math.Clamp(farHunt.EntranceTile.X + 4, -h + 8, h - 8),
                    Math.Clamp(farHunt.EntranceTile.Y + 3, -h + 8, h - 8),
                    0);
            }
            else if (archetype == SimulatedNpcArchetype.WanderingMerchant)
            {
                var city = ctx.Document.Cities[n % ctx.Document.Cities.Count];
                anchor = new TileCoord(city.TempleSpawn.X + 4, city.Bounds.MaxY + 3, 0);
            }
            else
            {
                var hunt = ctx.Document.Hunts[n % ctx.Document.Hunts.Count];
                anchor = hunt.EntranceTile;
            }

            if (!ctx.Grid.IsWalkableTerrain(anchor))
                anchor = FindFlatDrySiteNear(ctx, anchor.X, anchor.Y, radius: 3, minDistanceToExistingCities: 0);

            var patrol = new List<TileCoord> { anchor };
            foreach (var (dx, dy) in new[] { (4, 0), (4, 4), (0, 4) })
            {
                var wp = new TileCoord(Math.Clamp(anchor.X + dx, -h + 5, h - 5), Math.Clamp(anchor.Y + dy, -h + 5, h - 5), 0);
                if (ctx.Grid.IsWalkableTerrain(wp))
                    patrol.Add(wp);
            }

            var displayName = archetype switch
            {
                SimulatedNpcArchetype.Hunter => hunterNames[n % hunterNames.Length],
                SimulatedNpcArchetype.WanderingMerchant => merchantNames[n % merchantNames.Length],
                _ => renegadeNames[n % renegadeNames.Length]
            };

            ctx.Document.SimulatedNpcs.Add(new BakedSimulatedNpcSpec(
                $"sim_npc_{n + 1:D2}",
                displayName,
                archetype,
                personality,
                OutfitId: (ushort)(128 + (n % 7)),
                Level: archetype == SimulatedNpcArchetype.HostileRenegade ? (16 + (n * 4)) : (10 + (n * 3)),
                patrol,
                EquippedItemTemplateIds: ["crimson_katana_1h", "iron_vanguard_helm", "vital_elixir_flask"],
                ShortBarkKeys:
                [
                    archetype == SimulatedNpcArchetype.WanderingMerchant
                        ? "Rumor: tesouros antigos e chefes raros rondam as fronteiras distantes!"
                        : (archetype == SimulatedNpcArchetype.Hunter
                            ? "Fechando mais uma volta limpa na hunt!"
                            : "Essa estrada agora cobra pedagio!")
                ]));
        }
    }

    // =========================================================================
    // FECHAMENTO TOPOLÓGICO: GARANTE 100% DE ALCANÇABILIDADE IDA E VOLTA EM TODOS OS 13 ANDARES
    // =========================================================================
    private static void EnsureFullRoundTripConnectivity(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        var report = WorldCoherenceValidator.ValidateWorld(ctx.Grid, ctx.Document, ctx.Content);
        if (report.TotalWalkableTiles == report.RoundTripReachableTiles && report.IsValid)
            return;

        // 1) Remove qualquer célula Z > 0 que tenha perdido sustentação abaixo (ex.: após aplainamento de cidades/estruturas)
        var initialCells = ctx.Grid.EnumerateInitializedRichCells().ToDictionary(x => x.WorldTile, x => x.Cell);
        for (sbyte z = 1; z <= WorldGrid3D.MaxZ; z++)
        {
            foreach (var (coord, cell) in initialCells)
            {
                if (coord.Z != z || cell.IsHandLocked || cell.IsInsideStructure)
                    continue;
                var below = new TileCoord(coord.X, coord.Y, (sbyte)(z - 1));
                if (!ctx.Grid.TryGetRichCell(below, out var bCell) ||
                    ((bCell.SemanticFlags & TileSemanticFlags.MountainMassif) == 0 && !bCell.IsInsideStructure))
                {
                    ClearUpperTerrainAbove(ctx, coord.X, coord.Y, z, regionFilter);
                }
            }
        }

        // Remove rampas cujo destino superior em Z+1 não exista mais
        foreach (var (coord, cell) in ctx.Grid.EnumerateInitializedRichCells().Select(x => (x.WorldTile, x.Cell)).ToList())
        {
            if (!WorldCoherenceValidator.IsRamp(cell.Ground) || cell.IsHandLocked)
                continue;
            var (rdx, rdy) = WorldCoherenceValidator.RampDirectionDelta(cell.Ground);
            var up = new TileCoord(coord.X + rdx, coord.Y + rdy, (sbyte)(coord.Z + 1));
            if (!ctx.Grid.TryGetRichCell(up, out _) || !ctx.Grid.IsWalkableTerrain(up))
            {
                var fallback = coord.Z == 0 ? TerrainTileKind.Dirt : TerrainTileKind.MountainRock;
                SetCellRespectingLock(ctx, coord, cell with { Ground = fallback }, regionFilter);
            }
        }

        // Garante que o bolso seguro de fuga/descanso de cada hunt permaneça 100% caminhável
        foreach (var hunt in ctx.Document.Hunts)
        {
            var sp = hunt.SafeRestPocketTile;
            if (!ctx.Grid.IsWalkableTerrain(sp))
            {
                var sc = ctx.Grid.GetRichCell(sp);
                SetCellRespectingLock(ctx, sp, sc with
                {
                    Ground = sc.IsInsideStructure ? TerrainTileKind.WoodFloor : TerrainTileKind.Dirt,
                    Prop = TilePropKind.None,
                    SemanticFlags = (sc.SemanticFlags & ~TileSemanticFlags.MountainMassif) | TileSemanticFlags.SafeRestPocket
                }, regionFilter);
            }
        }

        // Garante que todo ponto de corda (RopeSpotUp) tenha piso acima 100% caminhável e desobstruído!
        foreach (var (_, coord, cell) in ctx.Grid.EnumerateInitializedRichCells().ToList())
        {
            if (cell.Ground != TerrainTileKind.RopeSpotUp || coord.Z >= WorldGrid3D.MaxZ) continue;
            var above = new TileCoord(coord.X, coord.Y, (sbyte)(coord.Z + 1));
            if (!ctx.Grid.IsWalkableTerrain(above))
            {
                var ac = ctx.Grid.GetRichCell(above);
                SetCellRespectingLock(ctx, above, ac with
                {
                    Ground = TerrainTileKind.Dirt,
                    Prop = ac.Prop == TilePropKind.ShovelMound ? TilePropKind.ShovelMound : TilePropKind.None,
                    SemanticFlags = (ac.SemanticFlags & ~TileSemanticFlags.MountainMassif) | TileSemanticFlags.SecretClue
                }, regionFilter);
            }
        }

        SanitizeRoadsBridgesAndTerrainCoherence(ctx, regionFilter);
        SanitizeAllDoorsAndApproaches(ctx, regionFilter);

        // 2) Garante que 100% dos tiles caminháveis pertençam à componente principal ida-e-volta do Templo Inicial!
        for (var healPass = 0; healPass < 6; healPass++)
        {
            var initialized = ctx.Grid.EnumerateInitializedRichCells().ToDictionary(x => x.WorldTile, x => x.Cell);
            var mainComponent = new HashSet<TileCoord>();
            var q = new Queue<TileCoord>();
            if (ctx.Grid.IsWalkableTerrain(ctx.Document.StarterTempleSpawn))
            {
                mainComponent.Add(ctx.Document.StarterTempleSpawn);
                q.Enqueue(ctx.Document.StarterTempleSpawn);
            }

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                foreach (var (dx, dy) in Cardinal4)
                {
                    var n = new TileCoord(cur.X + dx, cur.Y + dy, cur.Z);
                    if (initialized.ContainsKey(n) && IsWalkableForHealing(ctx.Grid, n, initialized) && mainComponent.Add(n))
                        q.Enqueue(n);
                }
                var cell = initialized[cur];
                if (cell.Ground == TerrainTileKind.StairsUp && initialized.ContainsKey(new TileCoord(cur.X, cur.Y, (sbyte)(cur.Z + 1))))
                {
                    var u = new TileCoord(cur.X, cur.Y, (sbyte)(cur.Z + 1));
                    if (mainComponent.Add(u)) q.Enqueue(u);
                }
                else if (cell.Ground == TerrainTileKind.StairsDown && initialized.ContainsKey(new TileCoord(cur.X, cur.Y, (sbyte)(cur.Z - 1))))
                {
                    var d = new TileCoord(cur.X, cur.Y, (sbyte)(cur.Z - 1));
                    if (mainComponent.Add(d)) q.Enqueue(d);
                }
                else if (WorldCoherenceValidator.IsRamp(cell.Ground))
                {
                    var (rdx, rdy) = WorldCoherenceValidator.RampDirectionDelta(cell.Ground);
                    var u = new TileCoord(cur.X + rdx, cur.Y + rdy, (sbyte)(cur.Z + 1));
                    if (initialized.ContainsKey(u) && mainComponent.Add(u)) q.Enqueue(u);
                }
                if (cur.Z > 0)
                {
                    foreach (var (dx, dy) in Cardinal4)
                    {
                        var belowRamp = new TileCoord(cur.X - dx, cur.Y - dy, (sbyte)(cur.Z - 1));
                        if (initialized.TryGetValue(belowRamp, out var bc) && WorldCoherenceValidator.IsRamp(bc.Ground))
                        {
                            var (rdx, rdy) = WorldCoherenceValidator.RampDirectionDelta(bc.Ground);
                            if (rdx == dx && rdy == dy && mainComponent.Add(belowRamp))
                                q.Enqueue(belowRamp);
                        }
                    }
                }
                if (cell.Ground == TerrainTileKind.TeleportPortal && WorldZonesAndTradeLayout.TryGetTeleportAt(cur, out var tp))
                {
                    if (initialized.ContainsKey(tp.Destination) && mainComponent.Add(tp.Destination))
                        q.Enqueue(tp.Destination);
                }
                else if (cell.Ground == TerrainTileKind.RopeSpotUp)
                {
                    var up = new TileCoord(cur.X, cur.Y, (sbyte)(cur.Z + 1));
                    if (initialized.ContainsKey(up) && mainComponent.Add(up))
                        q.Enqueue(up);
                }
                else if (cell.Prop == TilePropKind.ShovelMound)
                {
                    var dn = new TileCoord(cur.X, cur.Y, (sbyte)(cur.Z - 1));
                    if (initialized.ContainsKey(dn) && mainComponent.Add(dn))
                        q.Enqueue(dn);
                }
                foreach (var boat in ctx.Document.BoatRoutes)
                {
                    if (cur.Z == boat.FromBoatTile.Z && cur.ChebyshevDistance2D(boat.FromBoatTile) <= 1)
                    {
                        if (initialized.ContainsKey(boat.ToArrivalTile) && mainComponent.Add(boat.ToArrivalTile))
                            q.Enqueue(boat.ToArrivalTile);
                    }
                }
            }

            var disconnected = initialized
                .Where(kv => !mainComponent.Contains(kv.Key) && IsWalkableForHealing(ctx.Grid, kv.Key, initialized))
                .Select(kv => kv.Key)
                .ToList();
            if (disconnected.Count == 0)
                break;

            var bridgedAny = false;
            var visitedDisc = new HashSet<TileCoord>();
            foreach (var startDisc in disconnected)
            {
                if (!visitedDisc.Add(startDisc))
                    continue;

                var comp = new List<TileCoord>();
                var dq = new Queue<TileCoord>();
                dq.Enqueue(startDisc);
                while (dq.Count > 0)
                {
                    var cur = dq.Dequeue();
                    comp.Add(cur);
                    foreach (var (dx, dy) in Cardinal4)
                    {
                        var nb = new TileCoord(cur.X + dx, cur.Y + dy, cur.Z);
                        if (initialized.ContainsKey(nb) && !mainComponent.Contains(nb) && IsWalkableForHealing(ctx.Grid, nb, initialized) && visitedDisc.Add(nb))
                            dq.Enqueue(nb);
                    }
                }

                if (startDisc.Z > 0)
                {
                    // Platô superior sem rampa seca conectada -> remove o platô isolado para manter coerência 100%
                    foreach (var t in comp)
                    {
                        if (!initialized[t].IsHandLocked && !initialized[t].IsInsideStructure)
                        {
                            ClearUpperTerrainAbove(ctx, t.X, t.Y, t.Z, regionFilter);
                            bridgedAny = true;
                        }
                    }
                }
                else if (startDisc.Z < 0)
                {
                    // Bolsão subterrâneo isolado: NUNCA sela câmaras de dungeon (InsideStructure)!
                    var sameZMain = mainComponent.Where(m => m.Z == startDisc.Z).ToList();
                    if (sameZMain.Count > 0 && comp.Count >= 4)
                    {
                        var anchor = comp[0];
                        var nearest = sameZMain.MinBy(m => Manhattan(m, anchor));
                        var cx = anchor.X;
                        var cy = anchor.Y;
                        while (cx != nearest.X || cy != nearest.Y)
                        {
                            if (Math.Abs(nearest.X - cx) >= Math.Abs(nearest.Y - cy))
                                cx += Math.Sign(nearest.X - cx);
                            else
                                cy += Math.Sign(nearest.Y - cy);
                            var step = new TileCoord(cx, cy, startDisc.Z);
                            var sc = ctx.Grid.GetRichCell(step);
                            if (sc.Ground is not (TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.RopeSpotUp))
                            {
                                SetCellRespectingLock(ctx, step, new RichTileCell(
                                    TerrainTileKind.DungeonFloor, sc.Biome, TilePropKind.None, 0,
                                    sc.SemanticFlags | TileSemanticFlags.InsideStructure), regionFilter);
                            }
                        }
                        bridgedAny = true;
                    }
                    else if (!comp.Any(t => initialized[t].IsInsideStructure))
                    {
                        foreach (var t in comp)
                        {
                            var c = initialized[t];
                            if (c.IsHandLocked) continue;
                            SetCellRespectingLock(ctx, t, c with { Ground = TerrainTileKind.StoneWall, Prop = TilePropKind.None }, regionFilter);
                            bridgedAny = true;
                        }
                    }
                }
                else if (startDisc.Z == 0 && (comp.Count >= 16 || comp.Any(t => initialized[t].IsInsideStructure)))
                {
                    // Ilha/margem real ou estrutura -> conecta ao ponto mais próximo da malha principal (pontes só sobre água!)
                    var mainZ0 = mainComponent.Where(m => m.Z == 0 && !initialized[m].IsInsideStructure).ToList();
                    var anchor = comp.FirstOrDefault(t => !initialized[t].IsInsideStructure);
                    if (anchor == default && !comp.Contains(default))
                        anchor = comp.FirstOrDefault(t => initialized[t].Ground is TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor);
                    if (anchor == default && !comp.Contains(default))
                        anchor = comp[0];

                    var target = mainZ0.Count > 0
                        ? mainZ0.MinBy(m => Manhattan(m, anchor))
                        : ctx.Document.StarterTempleSpawn;

                    // Se o componente for 100% interno (porta bloqueada por parede/água), abre saída adjacente voltada ao alvo
                    if (initialized[anchor].IsInsideStructure)
                    {
                        var edge = comp.MinBy(t => Manhattan(t, target));
                        var stepX = Math.Sign(target.X - edge.X);
                        var stepY = Math.Sign(target.Y - edge.Y);
                        var wallCand = Math.Abs(target.X - edge.X) >= Math.Abs(target.Y - edge.Y)
                            ? new TileCoord(edge.X + stepX, edge.Y, 0)
                            : new TileCoord(edge.X, edge.Y + stepY, 0);
                        if (ctx.InBounds2D(wallCand.X, wallCand.Y))
                        {
                            var wc = ctx.Grid.GetRichCell(wallCand);
                            if (wc.Ground == TerrainTileKind.StoneWall || wc.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall)
                            {
                                SetCellRespectingLock(ctx, wallCand, wc with { Ground = TerrainTileKind.OpenDoor, Prop = TilePropKind.None }, regionFilter);
                            }
                            else if (wc.Prop != TilePropKind.None)
                            {
                                SetCellRespectingLock(ctx, wallCand, wc with { Prop = TilePropKind.None }, regionFilter);
                            }
                            anchor = wallCand;
                        }
                    }

                    var reached = healPass == 0 && CarveOrganicRoadAStar(ctx, target, anchor, TerrainTileKind.Dirt, halfWidth: 1, regionFilter);
                    if (!reached)
                    {
                        var hasStruct = comp.Any(t => initialized[t].IsInsideStructure);
                        if (hasStruct || comp.Count >= 400)
                        {
                            // Vale importante ou cidade cercada por cordilheira/água -> abre passo natural de montanha / aterro seco (se ponte não estabilizou em healPass >= 2)
                            CarveMountainPassToConnect(ctx, target, anchor, regionFilter, forceDryCauseway: healPass >= 2);
                        }
                        else
                        {
                            // Bolsão natural preso atrás de cordilheira na borda do mapa -> sela em rocha de montanha/água!
                            var touchesWater = comp.Any(t => HasLiquidWithinRadius(ctx, t.X, t.Y, 1));
                            foreach (var t in comp)
                            {
                                var c = initialized[t];
                                if (c.IsHandLocked || (regionFilter is not null && !regionFilter.Contains(t.X, t.Y)))
                                    continue;
                                var sealGround = (touchesWater || c.Biome == BiomeKind.CoastAndIslands) ? TerrainTileKind.Water : TerrainTileKind.MountainRock;
                                var sealFlags = sealGround == TerrainTileKind.MountainRock
                                    ? (c.SemanticFlags | TileSemanticFlags.MountainMassif)
                                    : c.SemanticFlags;
                                SetCellRespectingLock(ctx, t, c with { Ground = sealGround, Prop = TilePropKind.None, SemanticFlags = sealFlags }, regionFilter);
                            }
                        }
                    }
                    bridgedAny = true;
                }
                else if (startDisc.Z == 0)
                {
                    // Micro-bolsão isolado (< 16 tiles sem estrutura):
                    // 1) Se encosta em água, vira água contínua;
                    // 2) Se encosta em MountainMassif real, sela como MountainMassif;
                    // 3) Caso contrário (cercado por árvores/pedras em planície), abre 1 prop bloqueante adjacente
                    //    para reconectar ao terreno plano (ou coloca Boulder natural sem criar rocha de montanha solta na neve!).
                    var touchesWater = comp.Any(t => HasLiquidWithinRadius(ctx, t.X, t.Y, 1));
                    var touchesMountain = comp.Any(t => Cardinal4.Any(d =>
                        ctx.Grid.TryGetRichCell(new TileCoord(t.X + d.Dx, t.Y + d.Dy, 0), out var nc) &&
                        (nc.SemanticFlags & TileSemanticFlags.MountainMassif) != 0));

                    if (!touchesWater && !touchesMountain)
                    {
                        var openedProp = false;
                        foreach (var t in comp)
                        {
                            foreach (var (dx, dy) in Cardinal4)
                            {
                                var adj = new TileCoord(t.X + dx, t.Y + dy, 0);
                                if (!ctx.Grid.TryGetRichCell(adj, out var ac) || ac.IsHandLocked || ac.IsInsideStructure)
                                    continue;
                                if (ac.Prop is TilePropKind.TemperateTree or TilePropKind.PineTree or TilePropKind.SnowPineTree
                                    or TilePropKind.JungleTree or TilePropKind.PalmTree or TilePropKind.DeadTree
                                    or TilePropKind.SwampTree or TilePropKind.Cactus or TilePropKind.Boulder)
                                {
                                    SetCellRespectingLock(ctx, adj, ac with { Prop = TilePropKind.None }, regionFilter);
                                    openedProp = true;
                                    bridgedAny = true;
                                    break;
                                }
                            }
                            if (openedProp) break;
                        }
                        if (openedProp)
                            continue;
                    }

                    foreach (var t in comp)
                    {
                        var c = initialized[t];
                        if (c.IsHandLocked || (regionFilter is not null && !regionFilter.Contains(t.X, t.Y)))
                            continue;
                        if (touchesWater || c.Biome == BiomeKind.CoastAndIslands)
                        {
                            SetCellRespectingLock(ctx, t, c with { Ground = TerrainTileKind.Water, Prop = TilePropKind.None }, regionFilter);
                        }
                        else if (touchesMountain)
                        {
                            SetCellRespectingLock(ctx, t, c with
                            {
                                Ground = c.Biome == BiomeKind.VolcanicLands ? TerrainTileKind.VolcanicRock : TerrainTileKind.MountainRock,
                                Prop = TilePropKind.None,
                                SemanticFlags = c.SemanticFlags | TileSemanticFlags.MountainMassif
                            }, regionFilter);
                        }
                        else
                        {
                            SetCellRespectingLock(ctx, t, c with { Prop = TilePropKind.Boulder }, regionFilter);
                        }
                        bridgedAny = true;
                    }
                }
            }

            if (!bridgedAny)
                break;

            SanitizeRoadsBridgesAndTerrainCoherence(ctx, regionFilter);

            // Restaura SafeRestPocket e piso acima de RopeSpotUp caso alguma passada de saneamento os tenha obstruído
            foreach (var hunt in ctx.Document.Hunts)
            {
                var sp = hunt.SafeRestPocketTile;
                if (!ctx.Grid.IsWalkableTerrain(sp))
                {
                    var sc = ctx.Grid.GetRichCell(sp);
                    SetCellRespectingLock(ctx, sp, sc with
                    {
                        Ground = sc.IsInsideStructure ? TerrainTileKind.WoodFloor : TerrainTileKind.Dirt,
                        Prop = TilePropKind.None,
                        SemanticFlags = (sc.SemanticFlags & ~TileSemanticFlags.MountainMassif) | TileSemanticFlags.SafeRestPocket
                    }, regionFilter);
                }
            }
            foreach (var (_, coord, cell) in ctx.Grid.EnumerateInitializedRichCells().ToList())
            {
                if (cell.Ground != TerrainTileKind.RopeSpotUp || coord.Z >= WorldGrid3D.MaxZ) continue;
                var above = new TileCoord(coord.X, coord.Y, (sbyte)(coord.Z + 1));
                if (!ctx.Grid.IsWalkableTerrain(above))
                {
                    var ac = ctx.Grid.GetRichCell(above);
                    SetCellRespectingLock(ctx, above, ac with
                    {
                        Ground = TerrainTileKind.Dirt,
                        Prop = ac.Prop == TilePropKind.ShovelMound ? TilePropKind.ShovelMound : TilePropKind.None,
                        SemanticFlags = (ac.SemanticFlags & ~TileSemanticFlags.MountainMassif) | TileSemanticFlags.SecretClue
                    }, regionFilter);
                }
            }
        }

        SanitizeAllDoorsAndApproaches(ctx, regionFilter);
    }

    private static void CarveMountainPassToConnect(
        WorldGenPipelineContext ctx,
        TileCoord from,
        TileCoord to,
        WorldRect2D? regionFilter,
        bool forceDryCauseway = false)
    {
        // A* de passo de montanha: contorna estruturas internas (cidades/ruínas) e abre desfiladeiro natural em Z>0 ou ponte em água!
        var open = new PriorityQueue<TileCoord, int>();
        var cameFrom = new Dictionary<TileCoord, TileCoord>();
        var gScore = new Dictionary<TileCoord, int> { [from] = 0 };
        open.Enqueue(from, Manhattan(from, to) * 10);

        TileCoord best = from;
        var bestDist = Manhattan(from, to);
        var expanded = 0;

        while (open.Count > 0 && expanded++ < 90_000)
        {
            var cur = open.Dequeue();
            var d = Manhattan(cur, to);
            if (d < bestDist) { bestDist = d; best = cur; }
            if (d <= 1) { best = cur; break; }

            var curG = gScore[cur];
            foreach (var (dx, dy) in Cardinal4)
            {
                var nx = cur.X + dx;
                var ny = cur.Y + dy;
                if (!ctx.InBounds2D(nx, ny)) continue;
                var next = new TileCoord(nx, ny, 0);
                var cell = ctx.Grid.GetRichCell(next);
                if (cell.IsInsideStructure ||
                    cell.Ground is TerrainTileKind.StoneWall or TerrainTileKind.StairsUp or TerrainTileKind.StairsDown
                        or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp or TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor ||
                    WorldCoherenceValidator.IsRamp(cell.Ground))
                {
                    continue;
                }

                var adjStairs = false;
                foreach (var (sdx, sdy) in Cardinal4)
                {
                    var sg = ctx.Grid.GetTerrain(new TileCoord(nx + sdx, ny + sdy, 0));
                    if (sg is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown)
                    {
                        adjStairs = true;
                        break;
                    }
                }
                if (adjStairs)
                    continue;

                var (nix, niy) = ctx.ToIndex(nx, ny);
                var cost = ctx.SurfaceTopZ[nix, niy] > 0 ? 22 : (ctx.IsWaterMask[nix, niy] ? 28 : 10);
                var ng = curG + cost;
                if (!gScore.TryGetValue(next, out var prev) || ng < prev)
                {
                    gScore[next] = ng;
                    cameFrom[next] = cur;
                    open.Enqueue(next, ng + (Manhattan(next, to) * 10));
                }
            }
        }

        var path = new List<TileCoord> { best };
        var trace = best;
        while (cameFrom.TryGetValue(trace, out var parent))
        {
            trace = parent;
            path.Add(trace);
        }

        path.Reverse();
        foreach (var step in path)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    var wx = step.X + dx;
                    var wy = step.Y + dy;
                    if (!ctx.InBounds2D(wx, wy)) continue;
                    var (ix, iy) = ctx.ToIndex(wx, wy);
                    if (ctx.SurfaceTopZ[ix, iy] > 0)
                    {
                        var c = new TileCoord(wx, wy, 0);
                        var cur = ctx.Grid.GetRichCell(c);
                        if (cur.IsInsideStructure ||
                            cur.Ground is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp ||
                            WorldCoherenceValidator.IsRamp(cur.Ground))
                            continue;
                        ctx.SurfaceTopZ[ix, iy] = 0;
                        ClearUpperTerrainAbove(ctx, wx, wy, 1, regionFilter);
                        SetCellRespectingLock(ctx, c, cur with
                        {
                            Ground = TerrainTileKind.Dirt,
                            Prop = TilePropKind.None,
                            SemanticFlags = cur.SemanticFlags & ~TileSemanticFlags.MountainMassif
                        }, regionFilter);
                    }
                }
            }
        }
        if (!forceDryCauseway)
        {
            PaintRoadPathWithBridges(ctx, path, TerrainTileKind.Dirt, halfWidth: 1, regionFilter);
        }
        else
        {
            foreach (var step in path)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var wx = step.X + dx;
                        var wy = step.Y + dy;
                        if (!ctx.InBounds2D(wx, wy)) continue;
                        var c = new TileCoord(wx, wy, 0);
                        var sc = ctx.Grid.GetRichCell(c);
                        if (sc.IsInsideStructure || sc.IsHandLocked ||
                            sc.Ground is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp ||
                            WorldCoherenceValidator.IsRamp(sc.Ground))
                            continue;
                        var (wix, wiy) = ctx.ToIndex(wx, wy);
                        if (ctx.SurfaceTopZ[wix, wiy] > 0)
                        {
                            ctx.SurfaceTopZ[wix, wiy] = 0;
                            ClearUpperTerrainAbove(ctx, wx, wy, 1, regionFilter);
                        }
                        ctx.IsWaterMask[wix, wiy] = false;
                        SetCellRespectingLock(ctx, c, sc with
                        {
                            Ground = TerrainTileKind.Dirt,
                            Prop = TilePropKind.None,
                            SemanticFlags = (sc.SemanticFlags & ~(TileSemanticFlags.MountainMassif | TileSemanticFlags.BridgeSpan)) | TileSemanticFlags.RoadCorridor
                        }, regionFilter);
                    }
                }
            }
        }

        // Garantia matemática: todo passo do eixo central do passo de montanha DEVE terminar 100% caminhável!
        foreach (var step in path)
        {
            if (!ctx.InBounds2D(step.X, step.Y) || ctx.Grid.IsWalkableTerrain(step))
                continue;
            var sc = ctx.Grid.GetRichCell(step);
            if (sc.IsInsideStructure || sc.IsHandLocked)
                continue;
            var (six, siy) = ctx.ToIndex(step.X, step.Y);
            if (ctx.SurfaceTopZ[six, siy] > 0)
            {
                ctx.SurfaceTopZ[six, siy] = 0;
                ClearUpperTerrainAbove(ctx, step.X, step.Y, 1, regionFilter);
            }
            ctx.IsWaterMask[six, siy] = false;
            SetCellRespectingLock(ctx, step, sc with
            {
                Ground = TerrainTileKind.Dirt,
                Prop = TilePropKind.None,
                SemanticFlags = (sc.SemanticFlags & ~(TileSemanticFlags.MountainMassif | TileSemanticFlags.BridgeSpan)) | TileSemanticFlags.RoadCorridor
            }, regionFilter);
        }
    }

    private static bool RectOverlapsRoadOrBridge(WorldGenPipelineContext ctx, int minX, int minY, int maxX, int maxY)
    {
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                if (!ctx.InBounds2D(x, y)) continue;
                var cell = ctx.Grid.GetRichCell(new TileCoord(x, y, 0));
                if ((cell.SemanticFlags & (TileSemanticFlags.RoadCorridor | TileSemanticFlags.BridgeSpan)) != 0 ||
                    cell.Ground is TerrainTileKind.CobbleRoad or TerrainTileKind.Road or TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Saneador final de coerência de estradas, pontes e SQMs naturais:
    /// 1) Remove qualquer BridgeWood/BridgeStone seco sem água/lava real adjacente (jamais tábua no meio de estrada de terra!);
    /// 2) Remove WoodFloor/TownStone fora de estruturas e cidades;
    /// 3) Restaura manchas isoladas de 1 SQM de Dirt sobre CobbleRoad ou terreno estranho cercado nos 4 lados;
    /// 4) Aterra micro-poças isoladas (<= 3 tiles) encostadas em estradas.
    /// </summary>
    internal static void SanitizeRoadsBridgesAndTerrainCoherence(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        var h = ctx.HalfExtent;

        static bool IsLiquidTerrain(TerrainTileKind g) =>
            g is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.Waterfall;

        bool IsInsideAnyCityBounds(int wx, int wy) =>
            ctx.Document.Cities.Any(c => wx >= c.Bounds.MinX && wx <= c.Bounds.MaxX && wy >= c.Bounds.MinY && wy <= c.Bounds.MaxY);

        TerrainTileKind PickDryReplacementFor(int wx, int wy, RichTileCell cur)
        {
            var cobbleAdj = 0;
            var dirtAdj = 0;
            var naturalCounts = new Dictionary<TerrainTileKind, int>();
            foreach (var (dx, dy) in Cardinal4)
            {
                if (!ctx.InBounds2D(wx + dx, wy + dy)) continue;
                var ng = ctx.Grid.GetTerrain(new TileCoord(wx + dx, wy + dy, 0));
                if (ng == TerrainTileKind.CobbleRoad) cobbleAdj++;
                else if (ng is TerrainTileKind.Dirt or TerrainTileKind.Road) dirtAdj++;
                else if (!IsLiquidTerrain(ng) && ng is not (TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone or TerrainTileKind.StoneWall or TerrainTileKind.WoodFloor or TerrainTileKind.TownStone))
                    naturalCounts[ng] = naturalCounts.GetValueOrDefault(ng) + 1;
            }
            if (cobbleAdj > 0) return TerrainTileKind.CobbleRoad;
            if ((cur.SemanticFlags & TileSemanticFlags.RoadCorridor) != 0 || dirtAdj > 0) return TerrainTileKind.Dirt;
            if (naturalCounts.Count > 0) return naturalCounts.OrderByDescending(kv => kv.Value).First().Key;
            return ctx.Content.WorldGenV2.Biomes.First(b => b.Biome == cur.Biome).PrimaryGround;
        }

        // Passo 1A: Verifica todos os componentes conectados de BridgeWood / BridgeStone em Z=0
        var visitedBridge = new HashSet<(int X, int Y)>();
        for (var wy = -h; wy <= h; wy++)
        {
            for (var wx = -h; wx <= h; wx++)
            {
                if (regionFilter is not null && !regionFilter.Contains(wx, wy)) continue;
                if (visitedBridge.Contains((wx, wy))) continue;
                var c = new TileCoord(wx, wy, 0);
                var cell = ctx.Grid.GetRichCell(c);
                if (cell.IsInsideStructure || cell.Ground is not (TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone))
                    continue;

                var comp = new List<(int X, int Y)>();
                var q = new Queue<(int X, int Y)>();
                visitedBridge.Add((wx, wy));
                q.Enqueue((wx, wy));
                var adjacentLiquidTiles = new HashSet<(int X, int Y)>();
                var touchesBoat = false;

                while (q.Count > 0)
                {
                    var cur = q.Dequeue();
                    comp.Add(cur);
                    foreach (var (dx, dy) in Cardinal4)
                    {
                        var nx = cur.X + dx;
                        var ny = cur.Y + dy;
                        if (!ctx.InBounds2D(nx, ny)) continue;
                        var nc = ctx.Grid.GetRichCell(new TileCoord(nx, ny, 0));
                        if (nc.Prop == TilePropKind.BoatHull)
                            touchesBoat = true;
                        if (IsLiquidTerrain(nc.Ground))
                            adjacentLiquidTiles.Add((nx, ny));
                        else if (!nc.IsInsideStructure && nc.Ground is TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone && visitedBridge.Add((nx, ny)))
                            q.Enqueue((nx, ny));
                    }
                }

                // Ponte só é legítima se tocar pelo menos 2 tiles reais de água/lava (ou for píer com barco sobre água real)!
                if (adjacentLiquidTiles.Count < 2 && !(touchesBoat && adjacentLiquidTiles.Count >= 1))
                {
                    foreach (var (bx, by) in comp)
                    {
                        var bc = new TileCoord(bx, by, 0);
                        var bcell = ctx.Grid.GetRichCell(bc);
                        var rep = PickDryReplacementFor(bx, by, bcell);
                        var (bix, biy) = ctx.ToIndex(bx, by);
                        ctx.IsWaterMask[bix, biy] = false;
                        SetCellRespectingLock(ctx, bc, bcell with
                        {
                            Ground = rep,
                            SemanticFlags = bcell.SemanticFlags & ~TileSemanticFlags.BridgeSpan
                        }, regionFilter);
                    }
                }
            }
        }

        // Passo 1B: Sela o perímetro externo do continente (Norte, Sul, Leste e Oeste) com oceano costeiro orgânico
        // ANTES da regularização das pontes para que nenhuma ponte invada a fronteira externa do mapa!
        var coastSeed = (int)(ctx.Seed & 0x7FFFFFFF) ^ 0x5A17C0A5;
        for (var wy = -h; wy <= h; wy++)
        {
            for (var wx = -h; wx <= h; wx++)
            {
                var edgeDist = Math.Min(Math.Min(wx + h, h - wx), Math.Min(wy + h, h - wy));
                if (edgeDist > 5)
                    continue;
                if (regionFilter is not null && !regionFilter.Contains(wx, wy))
                    continue;

                var wave = (int)Math.Floor(LayeredWorldGeneratorV2.Fbm2D(wx * 0.08f, wy * 0.08f, coastSeed, 2) * 3.0f);
                var oceanBand = 3 + Math.Clamp(wave, 0, 2); // 3..5 SQMs orgânicos de oceano em todas as 4 bordas
                if (edgeDist < oceanBand)
                {
                    var oc = new TileCoord(wx, wy, 0);
                    var (ix, iy) = ctx.ToIndex(wx, wy);
                    ctx.IsWaterMask[ix, iy] = true;
                    ctx.SurfaceTopZ[ix, iy] = 0;
                    ClearUpperTerrainAbove(ctx, wx, wy, 1, regionFilter);
                    var curCell = ctx.Grid.GetRichCell(oc);
                    SetCellRespectingLock(ctx, oc, new RichTileCell(
                        TerrainTileKind.Water,
                        curCell.Biome,
                        TilePropKind.None,
                        0,
                        TileSemanticFlags.None), regionFilter);
                }
            }
        }

        // Remove rampas em Z=0 cujo patamar em Z=1 tenha sido removido pelo oceano costeiro ou por passes de montanha
        for (var wy = -h; wy <= h; wy++)
        {
            for (var wx = -h; wx <= h; wx++)
            {
                if (regionFilter is not null && !regionFilter.Contains(wx, wy)) continue;
                var c = new TileCoord(wx, wy, 0);
                var cell = ctx.Grid.GetRichCell(c);
                if (!WorldCoherenceValidator.IsRamp(cell.Ground) || cell.IsHandLocked) continue;
                var (rdx, rdy) = WorldCoherenceValidator.RampDirectionDelta(cell.Ground);
                var up = new TileCoord(wx + rdx, wy + rdy, 1);
                if (!ctx.Grid.TryGetRichCell(up, out _) || !ctx.Grid.IsWalkableTerrain(up))
                    SetCellRespectingLock(ctx, c, cell with { Ground = TerrainTileKind.Dirt }, regionFilter);
            }
        }

        // Passo 1C: Regulariza TODO componente de ponte para um RETÂNGULO RETO DE EXATAMENTE 3 SQMs DE LARGURA,
        // garantindo que cada tile da ponte tenha líquido próximo (<= 2 SQMs) e ZERO pontas tortas!
        bool HasLiquidOrBoatWithin2(int cx, int cy)
        {
            for (var dy = -2; dy <= 2; dy++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    if (!ctx.InBounds2D(cx + dx, cy + dy)) continue;
                    var nc = ctx.Grid.GetRichCell(new TileCoord(cx + dx, cy + dy, 0));
                    if (IsLiquidTerrain(nc.Ground) || nc.Prop == TilePropKind.BoatHull)
                        return true;
                }
            }
            return false;
        }

        bool CanPlaceBridgeTileAt(int cx, int cy)
        {
            if (Math.Abs(cx) >= h - 5 || Math.Abs(cy) >= h - 5) return false;
            if (!ctx.InBounds2D(cx, cy)) return false;
            var (ix, iy) = ctx.ToIndex(cx, cy);
            if (ctx.SurfaceTopZ[ix, iy] > 0) return false;
            var cell = ctx.Grid.GetRichCell(new TileCoord(cx, cy, 0));
            return !cell.IsHandLocked &&
                   (!cell.IsInsideStructure || cell.Ground is TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone) &&
                   cell.Ground is not (TerrainTileKind.StoneWall or TerrainTileKind.TownStone
                       or TerrainTileKind.StairsUp or TerrainTileKind.StairsDown
                       or TerrainTileKind.CaveHoleDown or TerrainTileKind.RopeSpotUp
                       or TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor) &&
                   !WorldCoherenceValidator.IsRamp(cell.Ground);
        }

        for (var normPass = 0; normPass < 4; normPass++)
        {
            var visitedNorm = new HashSet<(int X, int Y)>();
            var anyChanged = false;
            for (var wy = -h + 1; wy <= h - 1; wy++)
            {
                for (var wx = -h + 1; wx <= h - 1; wx++)
                {
                    if (regionFilter is not null && !regionFilter.Contains(wx, wy)) continue;
                    if (visitedNorm.Contains((wx, wy))) continue;
                    var c = new TileCoord(wx, wy, 0);
                    var cell = ctx.Grid.GetRichCell(c);
                    if (cell.Ground is not (TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone))
                        continue;

                    var comp = new List<(int X, int Y)>();
                    var q = new Queue<(int X, int Y)>();
                    visitedNorm.Add((wx, wy));
                    q.Enqueue((wx, wy));
                    var minX = wx; var maxX = wx; var minY = wy; var maxY = wy;
                    var stoneVotes = 0;

                    while (q.Count > 0)
                    {
                        var cur = q.Dequeue();
                        comp.Add(cur);
                        if (cur.X < minX) minX = cur.X;
                        if (cur.X > maxX) maxX = cur.X;
                        if (cur.Y < minY) minY = cur.Y;
                        if (cur.Y > maxY) maxY = cur.Y;
                        if (ctx.Grid.GetRichCell(new TileCoord(cur.X, cur.Y, 0)).Ground == TerrainTileKind.BridgeStone)
                            stoneVotes++;

                        foreach (var (dx, dy) in Cardinal4)
                        {
                            var nx = cur.X + dx;
                            var ny = cur.Y + dy;
                            if (!ctx.InBounds2D(nx, ny)) continue;
                            var nc = ctx.Grid.GetRichCell(new TileCoord(nx, ny, 0));
                            if (nc.Ground is TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone && visitedNorm.Add((nx, ny)))
                                q.Enqueue((nx, ny));
                        }
                    }

                    var w = maxX - minX + 1;
                    var hBox = maxY - minY + 1;
                    var allNearLiquid = comp.All(t => HasLiquidOrBoatWithin2(t.X, t.Y));
                    if ((w == 3 || hBox == 3) && comp.Count == w * hBox && allNearLiquid)
                        continue; // Já é um retângulo limpo de 3 SQMs com água próxima!

                    anyChanged = true;
                    var bKind = stoneVotes * 2 >= comp.Count ? TerrainTileKind.BridgeStone : TerrainTileKind.BridgeWood;

                    // Limpa primeiro todo o componente torto para restaurar água/terra original
                    foreach (var (bx, by) in comp)
                    {
                        var bc = new TileCoord(bx, by, 0);
                        var bcell = ctx.Grid.GetRichCell(bc);
                        var (bix, biy) = ctx.ToIndex(bx, by);
                        var rep = ctx.IsWaterMask[bix, biy]
                            ? (bKind == TerrainTileKind.BridgeStone ? TerrainTileKind.Lava : TerrainTileKind.Water)
                            : PickDryReplacementFor(bx, by, bcell);
                        SetCellRespectingLock(ctx, bc, bcell with
                        {
                            Ground = rep,
                            SemanticFlags = bcell.SemanticFlags & ~(TileSemanticFlags.BridgeSpan | TileSemanticFlags.InsideStructure)
                        }, regionFilter);
                    }

                    // Tenta reconstruir a melhor faixa reta de exatamente 3 SQMs de largura onde TODOS os 3 tiles da seção são válidos e próximos à água!
                    var keepHorizontal = w >= hBox;
                    if (keepHorizontal)
                    {
                        var bestY = (minY + maxY) / 2;
                        var bestStart = 0; var bestLen = 0;
                        for (var candY = Math.Max(minY, bestY - 1); candY <= Math.Min(maxY, bestY + 1); candY++)
                        {
                            var curStart = 0; var curLen = 0;
                            for (var rx = minX; rx <= maxX; rx++)
                            {
                                var sliceOk = CanPlaceBridgeTileAt(rx, candY - 1) && CanPlaceBridgeTileAt(rx, candY) && CanPlaceBridgeTileAt(rx, candY + 1) &&
                                              HasLiquidOrBoatWithin2(rx, candY - 1) && HasLiquidOrBoatWithin2(rx, candY) && HasLiquidOrBoatWithin2(rx, candY + 1);
                                if (sliceOk)
                                {
                                    if (curLen == 0) curStart = rx;
                                    curLen++;
                                    if (curLen > bestLen) { bestLen = curLen; bestStart = curStart; bestY = candY; }
                                }
                                else
                                {
                                    curLen = 0;
                                }
                            }
                        }

                        if (bestLen >= 2)
                        {
                            var clampedLen = Math.Min(bestLen, 16);
                            for (var rx = bestStart; rx < bestStart + clampedLen; rx++)
                            {
                                for (var ry = bestY - 1; ry <= bestY + 1; ry++)
                                {
                                    visitedNorm.Add((rx, ry));
                                    var rc = new TileCoord(rx, ry, 0);
                                    var rcell = ctx.Grid.GetRichCell(rc);
                                    SetCellRespectingLock(ctx, rc, rcell with
                                    {
                                        Ground = bKind,
                                        Prop = TilePropKind.None,
                                        SemanticFlags = (rcell.SemanticFlags & ~TileSemanticFlags.InsideStructure) | TileSemanticFlags.BridgeSpan | TileSemanticFlags.RoadCorridor
                                    }, regionFilter);
                                }
                            }
                            var trimL = bestStart;
                            var trimR = bestStart + clampedLen - 1;
                            bool SliceValidH(int rx) =>
                                ctx.Grid.GetTerrain(new TileCoord(rx, bestY - 1, 0)) == bKind &&
                                ctx.Grid.GetTerrain(new TileCoord(rx, bestY, 0)) == bKind &&
                                ctx.Grid.GetTerrain(new TileCoord(rx, bestY + 1, 0)) == bKind &&
                                HasLiquidOrBoatWithin2(rx, bestY - 1) && HasLiquidOrBoatWithin2(rx, bestY) && HasLiquidOrBoatWithin2(rx, bestY + 1);
                            while (trimL <= trimR && !SliceValidH(trimL))
                            {
                                for (var ry = bestY - 1; ry <= bestY + 1; ry++)
                                {
                                    var rc = new TileCoord(trimL, ry, 0);
                                    var rcell = ctx.Grid.GetRichCell(rc);
                                    var (rix, riy) = ctx.ToIndex(trimL, ry);
                                    SetCellRespectingLock(ctx, rc, rcell with
                                    {
                                        Ground = ctx.IsWaterMask[rix, riy] ? (bKind == TerrainTileKind.BridgeStone ? TerrainTileKind.Lava : TerrainTileKind.Water) : PickDryReplacementFor(trimL, ry, rcell),
                                        SemanticFlags = rcell.SemanticFlags & ~TileSemanticFlags.BridgeSpan
                                    }, regionFilter);
                                }
                                trimL++;
                            }
                            while (trimR >= trimL && !SliceValidH(trimR))
                            {
                                for (var ry = bestY - 1; ry <= bestY + 1; ry++)
                                {
                                    var rc = new TileCoord(trimR, ry, 0);
                                    var rcell = ctx.Grid.GetRichCell(rc);
                                    var (rix, riy) = ctx.ToIndex(trimR, ry);
                                    SetCellRespectingLock(ctx, rc, rcell with
                                    {
                                        Ground = ctx.IsWaterMask[rix, riy] ? (bKind == TerrainTileKind.BridgeStone ? TerrainTileKind.Lava : TerrainTileKind.Water) : PickDryReplacementFor(trimR, ry, rcell),
                                        SemanticFlags = rcell.SemanticFlags & ~TileSemanticFlags.BridgeSpan
                                    }, regionFilter);
                                }
                                trimR--;
                            }
                            var allSlicesValidH = true;
                            for (var rx = trimL; rx <= trimR; rx++)
                                if (!SliceValidH(rx)) { allSlicesValidH = false; break; }
                            if (!allSlicesValidH || (trimR - trimL + 1) < 2)
                            {
                                for (var rx = trimL; rx <= trimR; rx++)
                                    for (var ry = bestY - 1; ry <= bestY + 1; ry++)
                                    {
                                        var rc = new TileCoord(rx, ry, 0);
                                        var rcell = ctx.Grid.GetRichCell(rc);
                                        var (rix, riy) = ctx.ToIndex(rx, ry);
                                        SetCellRespectingLock(ctx, rc, rcell with
                                        {
                                            Ground = ctx.IsWaterMask[rix, riy] ? (bKind == TerrainTileKind.BridgeStone ? TerrainTileKind.Lava : TerrainTileKind.Water) : PickDryReplacementFor(rx, ry, rcell),
                                            SemanticFlags = rcell.SemanticFlags & ~TileSemanticFlags.BridgeSpan
                                        }, regionFilter);
                                    }
                            }
                        }
                    }
                    else
                    {
                        var bestX = (minX + maxX) / 2;
                        var bestStart = 0; var bestLen = 0;
                        for (var candX = Math.Max(minX, bestX - 1); candX <= Math.Min(maxX, bestX + 1); candX++)
                        {
                            var curStart = 0; var curLen = 0;
                            for (var ry = minY; ry <= maxY; ry++)
                            {
                                var sliceOk = CanPlaceBridgeTileAt(candX - 1, ry) && CanPlaceBridgeTileAt(candX, ry) && CanPlaceBridgeTileAt(candX + 1, ry) &&
                                              HasLiquidOrBoatWithin2(candX - 1, ry) && HasLiquidOrBoatWithin2(candX, ry) && HasLiquidOrBoatWithin2(candX + 1, ry);
                                if (sliceOk)
                                {
                                    if (curLen == 0) curStart = ry;
                                    curLen++;
                                    if (curLen > bestLen) { bestLen = curLen; bestStart = curStart; bestX = candX; }
                                }
                                else
                                {
                                    curLen = 0;
                                }
                            }
                        }

                        if (bestLen >= 2)
                        {
                            var clampedLen = Math.Min(bestLen, 16);
                            for (var ry = bestStart; ry < bestStart + clampedLen; ry++)
                            {
                                for (var rx = bestX - 1; rx <= bestX + 1; rx++)
                                {
                                    visitedNorm.Add((rx, ry));
                                    var rc = new TileCoord(rx, ry, 0);
                                    var rcell = ctx.Grid.GetRichCell(rc);
                                    SetCellRespectingLock(ctx, rc, rcell with
                                    {
                                        Ground = bKind,
                                        Prop = TilePropKind.None,
                                        SemanticFlags = (rcell.SemanticFlags & ~TileSemanticFlags.InsideStructure) | TileSemanticFlags.BridgeSpan | TileSemanticFlags.RoadCorridor
                                    }, regionFilter);
                                }
                            }
                            var trimT = bestStart;
                            var trimB = bestStart + clampedLen - 1;
                            bool SliceValidV(int ry) =>
                                ctx.Grid.GetTerrain(new TileCoord(bestX - 1, ry, 0)) == bKind &&
                                ctx.Grid.GetTerrain(new TileCoord(bestX, ry, 0)) == bKind &&
                                ctx.Grid.GetTerrain(new TileCoord(bestX + 1, ry, 0)) == bKind &&
                                HasLiquidOrBoatWithin2(bestX - 1, ry) && HasLiquidOrBoatWithin2(bestX, ry) && HasLiquidOrBoatWithin2(bestX + 1, ry);
                            while (trimT <= trimB && !SliceValidV(trimT))
                            {
                                for (var rx = bestX - 1; rx <= bestX + 1; rx++)
                                {
                                    var rc = new TileCoord(rx, trimT, 0);
                                    var rcell = ctx.Grid.GetRichCell(rc);
                                    var (rix, riy) = ctx.ToIndex(rx, trimT);
                                    SetCellRespectingLock(ctx, rc, rcell with
                                    {
                                        Ground = ctx.IsWaterMask[rix, riy] ? (bKind == TerrainTileKind.BridgeStone ? TerrainTileKind.Lava : TerrainTileKind.Water) : PickDryReplacementFor(rx, trimT, rcell),
                                        SemanticFlags = rcell.SemanticFlags & ~TileSemanticFlags.BridgeSpan
                                    }, regionFilter);
                                }
                                trimT++;
                            }
                            while (trimB >= trimT && !SliceValidV(trimB))
                            {
                                for (var rx = bestX - 1; rx <= bestX + 1; rx++)
                                {
                                    var rc = new TileCoord(rx, trimB, 0);
                                    var rcell = ctx.Grid.GetRichCell(rc);
                                    var (rix, riy) = ctx.ToIndex(rx, trimB);
                                    SetCellRespectingLock(ctx, rc, rcell with
                                    {
                                        Ground = ctx.IsWaterMask[rix, riy] ? (bKind == TerrainTileKind.BridgeStone ? TerrainTileKind.Lava : TerrainTileKind.Water) : PickDryReplacementFor(rx, trimB, rcell),
                                        SemanticFlags = rcell.SemanticFlags & ~TileSemanticFlags.BridgeSpan
                                    }, regionFilter);
                                }
                                trimB--;
                            }
                            var allSlicesValidV = true;
                            for (var ry = trimT; ry <= trimB; ry++)
                                if (!SliceValidV(ry)) { allSlicesValidV = false; break; }
                            if (!allSlicesValidV || (trimB - trimT + 1) < 2)
                            {
                                for (var ry = trimT; ry <= trimB; ry++)
                                    for (var rx = bestX - 1; rx <= bestX + 1; rx++)
                                    {
                                        var rc = new TileCoord(rx, ry, 0);
                                        var rcell = ctx.Grid.GetRichCell(rc);
                                        var (rix, riy) = ctx.ToIndex(rx, ry);
                                        SetCellRespectingLock(ctx, rc, rcell with
                                        {
                                            Ground = ctx.IsWaterMask[rix, riy] ? (bKind == TerrainTileKind.BridgeStone ? TerrainTileKind.Lava : TerrainTileKind.Water) : PickDryReplacementFor(rx, ry, rcell),
                                            SemanticFlags = rcell.SemanticFlags & ~TileSemanticFlags.BridgeSpan
                                        }, regionFilter);
                                    }
                            }
                        }
                    }
                }
            }
            if (!anyChanged)
                break;
        }

        // Passo 2: Remove WoodFloor/TownStone fora de estruturas e cidades + remove micro-manchas isoladas de 1 SQM!
        for (var wy = -h + 1; wy <= h - 1; wy++)
        {
            for (var wx = -h + 1; wx <= h - 1; wx++)
            {
                if (regionFilter is not null && !regionFilter.Contains(wx, wy)) continue;
                var c = new TileCoord(wx, wy, 0);
                var cell = ctx.Grid.GetRichCell(c);
                if (cell.IsInsideStructure || cell.IsHandLocked)
                    continue;
                if ((cell.SemanticFlags & TileSemanticFlags.MountainMassif) != 0)
                    continue;
                if (cell.Ground is TerrainTileKind.StairsUp or TerrainTileKind.StairsDown or TerrainTileKind.CaveHoleDown
                    or TerrainTileKind.RopeSpotUp or TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor
                    or TerrainTileKind.StoneWall or TerrainTileKind.TeleportPortal or TerrainTileKind.ShopCounter ||
                    WorldCoherenceValidator.IsRamp(cell.Ground))
                    continue;

                if (cell.Ground is TerrainTileKind.WoodFloor or TerrainTileKind.TownStone && !IsInsideAnyCityBounds(wx, wy))
                {
                    var rep = PickDryReplacementFor(wx, wy, cell);
                    SetCellRespectingLock(ctx, c, cell with { Ground = rep }, regionFilter);
                    continue;
                }

                // Restaura 1 SQM de Dirt/terreno solto cravado dentro de uma rodovia CobbleRoad (3+ vizinhos cardinais CobbleRoad)
                if (cell.Ground != TerrainTileKind.CobbleRoad &&
                    cell.Ground is not (TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone) &&
                    !IsLiquidTerrain(cell.Ground))
                {
                    var n0 = ctx.Grid.GetTerrain(new TileCoord(wx, wy - 1, 0));
                    var n1 = ctx.Grid.GetTerrain(new TileCoord(wx + 1, wy, 0));
                    var n2 = ctx.Grid.GetTerrain(new TileCoord(wx, wy + 1, 0));
                    var n3 = ctx.Grid.GetTerrain(new TileCoord(wx - 1, wy, 0));

                    var cobbleCount = (n0 == TerrainTileKind.CobbleRoad ? 1 : 0) + (n1 == TerrainTileKind.CobbleRoad ? 1 : 0) +
                                      (n2 == TerrainTileKind.CobbleRoad ? 1 : 0) + (n3 == TerrainTileKind.CobbleRoad ? 1 : 0);
                    if (cobbleCount >= 3 && cell.Prop == TilePropKind.None)
                    {
                        SetCellRespectingLock(ctx, c, cell with
                        {
                            Ground = TerrainTileKind.CobbleRoad,
                            SemanticFlags = cell.SemanticFlags | TileSemanticFlags.RoadCorridor
                        }, regionFilter);
                        continue;
                    }

                    // Qualquer mancha seca isolada de 1 único SQM cercada nos 4 lados cardinais pelo MESMO terreno natural
                    if (n0 == n1 && n1 == n2 && n2 == n3 && n0 != cell.Ground &&
                        cell.Prop == TilePropKind.None &&
                        !IsLiquidTerrain(n0) &&
                        n0 is not (TerrainTileKind.StoneWall or TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor
                            or TerrainTileKind.BridgeWood or TerrainTileKind.BridgeStone or TerrainTileKind.WoodFloor or TerrainTileKind.TownStone))
                    {
                        SetCellRespectingLock(ctx, c, cell with { Ground = n0 }, regionFilter);
                    }
                }
            }
        }
    }

    private static void SanitizeAllDoorsAndApproaches(WorldGenPipelineContext ctx, WorldRect2D? regionFilter)
    {
        static bool IsWallLike(WorldGrid3D grid, TileCoord c)
        {
            if (!grid.TryGetRichCell(c, out var cell)) return false;
            return cell.Ground == TerrainTileKind.StoneWall ||
                   cell.Prop is TilePropKind.WoodWall or TilePropKind.SandstoneWall or TilePropKind.SnowStoneWall;
        }

        var doors = ctx.Grid.EnumerateInitializedRichCells()
            .Where(t => t.Cell.Ground is TerrainTileKind.OpenDoor or TerrainTileKind.ClosedDoor)
            .Select(t => (t.WorldTile, t.Cell))
            .ToList();

        foreach (var (coord, cell) in doors)
        {
            if (regionFilter is not null && !regionFilter.Contains(coord.X, coord.Y))
                continue;

            var wN = IsWallLike(ctx.Grid, new TileCoord(coord.X, coord.Y - 1, coord.Z));
            var wS = IsWallLike(ctx.Grid, new TileCoord(coord.X, coord.Y + 1, coord.Z));
            var wW = IsWallLike(ctx.Grid, new TileCoord(coord.X - 1, coord.Y, coord.Z));
            var wE = IsWallLike(ctx.Grid, new TileCoord(coord.X + 1, coord.Y, coord.Z));

            TileCoord[] approaches;
            if (wW && wE)
                approaches = [new TileCoord(coord.X, coord.Y - 1, coord.Z), new TileCoord(coord.X, coord.Y + 1, coord.Z)];
            else if (wN && wS)
                approaches = [new TileCoord(coord.X - 1, coord.Y, coord.Z), new TileCoord(coord.X + 1, coord.Y, coord.Z)];
            else
            {
                // Porta sem moldura de parede (sobreposição rara) -> converte em piso limpo
                SetCellRespectingLock(ctx, coord, cell with { Ground = TerrainTileKind.Dirt, Prop = TilePropKind.None }, regionFilter);
                continue;
            }

            foreach (var app in approaches)
            {
                if (!ctx.InBounds2D(app.X, app.Y)) continue;
                if (coord.Z == 0)
                {
                    var (ix, iy) = ctx.ToIndex(app.X, app.Y);
                    ctx.IsWaterMask[ix, iy] = false;
                    ctx.SurfaceTopZ[ix, iy] = 0;
                    ClearUpperTerrainAbove(ctx, app.X, app.Y, 1, regionFilter);
                }
                var ac = ctx.Grid.GetRichCell(app);
                if (!ctx.Grid.IsWalkableTerrain(app) && ac.Ground != TerrainTileKind.ClosedDoor)
                {
                    var clearGround = ac.IsInsideStructure ? TerrainTileKind.WoodFloor : TerrainTileKind.Dirt;
                    SetCellRespectingLock(ctx, app, ac with
                    {
                        Ground = clearGround,
                        Prop = TilePropKind.None,
                        SemanticFlags = ac.SemanticFlags & ~TileSemanticFlags.MountainMassif
                    }, regionFilter);
                }
            }
        }
    }

    private static bool IsWalkableForHealing(WorldGrid3D grid, TileCoord c, Dictionary<TileCoord, RichTileCell> cells)
    {
        if (grid.IsWalkableTerrain(c))
            return true;
        return cells.TryGetValue(c, out var cell) && cell.Ground == TerrainTileKind.ClosedDoor;
    }
}
