using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>Each town knows where the others are, for trading later (decision 656). Pure rules.</summary>
public static class Neighbours
{
    public static void Share(IEnumerable<TownData> towns)
    {
        var all = towns.ToList();
        foreach (var town in all)
            town.Neighbours = all.Where(o => o != town).Select(o => new NeighbourData { Name = o.Name, At = o.Center }).ToList();
    }
}
