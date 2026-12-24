using Slopia.Contracts;

namespace Slopia.Server;

/// <summary>
/// Indexador espacial em células 16×16 por andar Z para replicação AOI estilo Tibia em O(1).
/// </summary>
public sealed class SpatialAoiGrid
{
    public const int CellSize = 16;

    private readonly Dictionary<(int Cx, int Cy, sbyte Z), HashSet<ulong>> _cells = [];
    private readonly Dictionary<ulong, (int Cx, int Cy, sbyte Z)> _entityCell = [];

    public void Upsert(ulong entityId, TileCoord coord)
    {
        var nextKey = ToCellKey(coord);
        if (_entityCell.TryGetValue(entityId, out var prevKey))
        {
            if (prevKey == nextKey)
                return;

            if (_cells.TryGetValue(prevKey, out var prevSet))
            {
                prevSet.Remove(entityId);
                if (prevSet.Count == 0)
                    _cells.Remove(prevKey);
            }
        }

        if (!_cells.TryGetValue(nextKey, out var nextSet))
        {
            nextSet = [];
            _cells[nextKey] = nextSet;
        }

        nextSet.Add(entityId);
        _entityCell[entityId] = nextKey;
    }

    public void Remove(ulong entityId)
    {
        if (!_entityCell.Remove(entityId, out var key))
            return;

        if (_cells.TryGetValue(key, out var set))
        {
            set.Remove(entityId);
            if (set.Count == 0)
                _cells.Remove(key);
        }
    }

    public IReadOnlyList<ulong> QueryViewport(TileCoord center, int halfWidthSqm = 11, int halfHeightSqm = 9)
    {
        var result = new List<ulong>(16);
        QueryViewportInto(center, halfWidthSqm, halfHeightSqm, result);
        return result;
    }

    public void QueryViewportInto(TileCoord center, int halfWidthSqm, int halfHeightSqm, List<ulong> destination)
    {
        destination.Clear();
        var minCx = FloorDiv(center.X - halfWidthSqm, CellSize);
        var maxCx = FloorDiv(center.X + halfWidthSqm, CellSize);
        var minCy = FloorDiv(center.Y - halfHeightSqm, CellSize);
        var maxCy = FloorDiv(center.Y + halfHeightSqm, CellSize);

        for (var cy = minCy; cy <= maxCy; cy++)
        {
            for (var cx = minCx; cx <= maxCx; cx++)
            {
                if (_cells.TryGetValue((cx, cy, center.Z), out var bucket))
                {
                    foreach (var id in bucket)
                        destination.Add(id);
                }
            }
        }
    }

    private static (int Cx, int Cy, sbyte Z) ToCellKey(TileCoord c) =>
        (FloorDiv(c.X, CellSize), FloorDiv(c.Y, CellSize), c.Z);

    private static int FloorDiv(int a, int b) =>
        a >= 0 ? a / b : ((a - b + 1) / b);
}
