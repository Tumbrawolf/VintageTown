using System;
using System.Collections.Generic;

namespace VintageTowns.Core;

/// <summary>
/// The shape of a town's graveyard (decision 700): a small fenced plot, three graves to a row, the fence moving back as rows are
/// needed. Offsets are from the corner by the gate.
/// </summary>
public static class Graveyard
{
    public const int Width = 7, Columns = 3, FewestRows = 3, MostRows = 8, MostDepth = MostRows * 2 + 1;

    public static int Rows(int graves) => Math.Clamp((graves + Columns - 1) / Columns, FewestRows, MostRows);
    public static int Depth(int graves) => Rows(graves) * 2 + 1;
    public static int Holds => Columns * MostRows;

    /// <summary>Where the grave of this number lies.</summary>
    public static (int dx, int dz) Spot(int i) => (1 + 2 * (i % Columns), 1 + 2 * (i / Columns));

    /// <summary>The posts round a yard this deep: each with the way its rails run, and the gate in the middle of the near side.</summary>
    public static IEnumerable<(int dx, int dz, string shape, bool gate)> Fence(int depth)
    {
        for (int dx = 0; dx < Width; dx++)
            for (int dz = 0; dz < depth; dz++)
            {
                bool west = dx == 0, east = dx == Width - 1, near = dz == 0, far = dz == depth - 1;
                if (!(west || east || near || far)) continue;
                bool gate = near && dx == Width / 2;
                string shape = gate ? "n" : west && near ? "es" : east && near ? "sw" : west && far ? "ne" : east && far ? "nw" : near || far ? "ew" : "ns";
                yield return (dx, dz, shape, gate);
            }
    }
}
