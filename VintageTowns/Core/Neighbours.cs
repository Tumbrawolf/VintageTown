using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>Each town knows where the others are, for trading later (decision 656). Pure rules.</summary>
public static class Neighbours
{
    /// <summary>The most towns each one knows the way to: its nearest.</summary>
    public const int Known = 20;

    public static void Share(IEnumerable<TownData> towns)
    {
        var all = towns.ToList();
        int others = System.Math.Min(Known, all.Count - 1);
        foreach (var town in all)
        {
            // Towns don't move: only a change in how many there are is worth working out again
            if (town.Neighbours.Count == others) continue;
            town.Neighbours = all.Where(o => o != town)
                .OrderBy(o => System.Math.Pow(o.Center.X - town.Center.X, 2) + System.Math.Pow(o.Center.Z - town.Center.Z, 2))
                .Take(Known).Select(o => new NeighbourData { Name = o.Name, At = o.Center }).ToList();
        }
    }
}
