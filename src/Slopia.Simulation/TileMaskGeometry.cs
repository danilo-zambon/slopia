using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

/// <summary>
/// Projeta matrizes declarativas TileMask (ondas, feixes, anéis, explosões estilo Tibia)
/// no grid 3D rotacionando-as pela direção cardinal (North/East/South/West) e filtrando LoS.
/// </summary>
public static class TileMaskGeometry
{
    public static int CountActiveCells(TileMaskDefinition mask)
    {
        var count = 0;
        foreach (var row in mask.Rows)
        {
            foreach (var ch in row)
            {
                if (ch is '1' or 'X')
                    count++;
            }
        }
        return Math.Max(1, count);
    }

    public static IReadOnlyList<TileCoord> ProjectMask(
        TileMaskDefinition mask,
        TileCoord origin,
        GridDirection facing,
        WorldGrid3D? losGrid = null,
        bool requireLineOfSight = true)
    {
        var cardinal = facing.ToCardinalFacing(GridDirection.North);
        var anchorRow = -1;
        var anchorCol = -1;

        for (var r = 0; r < mask.Rows.Count; r++)
        {
            var row = mask.Rows[r];
            for (var c = 0; c < row.Length; c++)
            {
                if (row[c] is 'C' or 'X')
                {
                    anchorRow = r;
                    anchorCol = c;
                    break;
                }
            }
            if (anchorRow >= 0)
                break;
        }

        if (anchorRow < 0)
            throw new InvalidOperationException($"TileMask '{mask.Id}' sem âncora 'C' ou 'X'.");

        var result = new List<TileCoord>();
        for (var r = 0; r < mask.Rows.Count; r++)
        {
            var row = mask.Rows[r];
            for (var c = 0; c < row.Length; c++)
            {
                if (row[c] is not ('1' or 'X'))
                    continue;

                // Vetor relativo na orientação Norte padrão (c - anchorCol = Leste, r - anchorRow = Sul; Norte é r < anchorRow -> relY < 0)
                var relX = c - anchorCol;
                var relY = r - anchorRow;

                var (rotX, rotY) = RotateFromNorth(relX, relY, cardinal);
                var worldCoord = new TileCoord(origin.X + rotX, origin.Y + rotY, origin.Z);

                if (losGrid is not null && requireLineOfSight && !losGrid.HasLineOfSight(origin, worldCoord))
                    continue;

                result.Add(worldCoord);
            }
        }

        return result;
    }

    private static (int Dx, int Dy) RotateFromNorth(int nx, int ny, GridDirection cardinal) => cardinal switch
    {
        GridDirection.North => (nx, ny),
        GridDirection.East => (-ny, nx),
        GridDirection.South => (-nx, -ny),
        GridDirection.West => (ny, -nx),
        _ => (nx, ny)
    };
}
