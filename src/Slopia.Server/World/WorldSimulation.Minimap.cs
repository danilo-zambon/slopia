using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Server.World;

public sealed partial class WorldSimulation
{
    public const int FogSectorSize = 16;

    private static int WorldToSector(int coord) =>
        coord >= 0 ? coord / FogSectorSize : ((coord + 1) / FogSectorSize) - 1;

    /// <summary>
    /// Revela os setores (16x16 tiles) ao redor do jogador no andar Z atual,
    /// com cache O(1) em memória para zero escrita em SQLite enquanto caminha no mesmo setor.
    /// </summary>
    private void RevealExploredSectorsAroundPlayerLocked(ConnectedPlayer player)
    {
        if (player.InstanceId is not null)
            return;

        if (!player.ExploredSectorsLoaded)
        {
            player.ExploredSectorsLoaded = true;
            foreach (var sec in _database.LoadExploredSectors(player.Record.Id))
            {
                player.ExploredSectorsCache[(sec.SectorX, sec.SectorY, sec.Z)] = sec;
            }
        }

        var centerSx = WorldToSector(player.Record.X);
        var centerSy = WorldToSector(player.Record.Y);
        var z = player.Record.Z;

        List<ExploredSectorDto>? newlyDiscovered = null;
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var sx = centerSx + dx;
                var sy = centerSy + dy;
                var key = (sx, sy, z);
                if (player.ExploredSectorsCache.ContainsKey(key))
                    continue;

                var midX = sx * FogSectorSize + (FogSectorSize / 2);
                var midY = sy * FogSectorSize + (FogSectorSize / 2);
                var biome = Map.GetBiome(midX, midY, z);
                var hunt = Map.GetHuntZoneAt(midX, midY, z);
                var distFromSpawn = Math.Sqrt(Math.Pow(midX - Map.TownSpawn.X, 2) + Math.Pow(midY - Map.TownSpawn.Y, 2));
                var recLevel = Math.Clamp((int)Math.Round(1 + distFromSpawn * 0.42 + (z < 0 ? Math.Abs(z) * 12 : 0)), 1, 100);

                var dto = new ExploredSectorDto(
                    sx,
                    sy,
                    z,
                    biome,
                    hunt?.Name,
                    recLevel,
                    hunt?.SpeciesNames is { Count: > 0 } sp ? [.. sp] : null);

                player.ExploredSectorsCache[key] = dto;
                newlyDiscovered ??= [];
                newlyDiscovered.Add(dto);
            }
        }

        if (newlyDiscovered is { Count: > 0 })
        {
            _database.UpsertExploredSectors(player.Record.Id, newlyDiscovered);
        }
    }

    private void HandleRequestWorldMapLocked(ConnectedPlayer player, int requestedFloorZ, List<OutboundMessage> outbox)
    {
        RevealExploredSectorsAroundPlayerLocked(player);
        var z = Math.Clamp(requestedFloorZ, ProceduralMapGenerator.MinZ, ProceduralMapGenerator.MaxZ);
        outbox.Add(new OutboundMessage(player.Record.Id, BuildWorldMapStateLocked(player, z)));
    }

    private WorldMapStateMessage BuildWorldMapStateLocked(ConnectedPlayer player, int floorZ)
    {
        var sectors = player.ExploredSectorsCache.Values
            .Where(s => s.Z == floorZ)
            .ToList();

        var exploredKeys = new HashSet<(int X, int Y)>(sectors.Select(s => (s.SectorX, s.SectorY)));
        var pois = new List<WorldMapPoiDto>();

        // 1. Cidades (sempre visíveis no andar Z=0 como referência de navegação)
        if (floorZ == 0)
        {
            foreach (var city in Map.Cities)
            {
                var cx = (city.MinX + city.MaxX) / 2;
                var cy = (city.MinY + city.MaxY) / 2;
                pois.Add(new WorldMapPoiDto($"city_{city.Name}", city.Name, "city", cx, cy, 0, 1, "Cidade Segura (Depot, Forja, NPCs e Waystone)"));
            }
        }

        // 2. Waystones descobertas neste andar Z
        foreach (var ws in Map.Structures.Waystones)
        {
            if (ws.Z != floorZ) continue;
            if (player.Record.DiscoveredWaystoneIds.Contains(ws.Id, StringComparer.OrdinalIgnoreCase) || ws.Kind == WaystoneKind.City)
            {
                pois.Add(new WorldMapPoiDto(ws.Id, ws.Name, "waystone", ws.X, ws.Y, ws.Z, ws.RecommendedLevel, $"Waystone ({ws.RegionLabel})"));
            }
        }

        // 3. Estruturas físicas descobertas (Masmorras e Raides) neste andar
        foreach (var st in Map.Structures.Structures)
        {
            if (floorZ < st.MinZ || floorZ > st.MaxZ) continue;
            if (st.Kind is not (StructureKind.Dungeon or StructureKind.Raid)) continue;
            if (!exploredKeys.Contains((WorldToSector(st.CenterX), WorldToSector(st.CenterY)))) continue;
            var kind = st.Kind == StructureKind.Raid ? "raid" : "dungeon";
            pois.Add(new WorldMapPoiDto(st.Id, st.Name, kind, st.CenterX, st.CenterY, floorZ, st.RecommendedLevel, st.LorePlaque));
        }

        // 4. Hunts descobertas neste andar Z (agrupadas por nome para evitar poluição visual)
        var addedHunts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sec in sectors)
        {
            if (string.IsNullOrWhiteSpace(sec.HuntName)) continue;
            var key = $"{sec.HuntName}:{sec.SectorX / 3}:{sec.SectorY / 3}";
            if (!addedHunts.Add(key)) continue;
            var hx = sec.SectorX * FogSectorSize + (FogSectorSize / 2);
            var hy = sec.SectorY * FogSectorSize + (FogSectorSize / 2);
            var speciesText = sec.HuntSpecies is { Count: > 0 } ? $"Monstros: {string.Join(", ", sec.HuntSpecies)}" : "Area de Caca";
            pois.Add(new WorldMapPoiDto($"hunt_{sec.SectorX}_{sec.SectorY}_{sec.Z}", sec.HuntName, "hunt", hx, hy, sec.Z, sec.RecommendedLevel, speciesText));
        }

        // 5. Local da Última Morte (se no andar Z selecionado)
        if (player.LastDeathX.HasValue && player.LastDeathY.HasValue && player.LastDeathZ == floorZ)
        {
            pois.Add(new WorldMapPoiDto("last_death", "Ultima Morte", "death", player.LastDeathX.Value, player.LastDeathY.Value, floorZ, player.Record.Level, "Local da sua ultima queda"));
        }

        return new WorldMapStateMessage(floorZ, sectors, pois, player.LastDeathX, player.LastDeathY, player.LastDeathZ);
    }
}
