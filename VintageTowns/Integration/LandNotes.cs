using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>What one look over a piece of land found worth knowing: what a scout sees, and a new town's first survey.</summary>
public sealed class LandNotes
{
    private readonly Dictionary<string, (BlockCoord pos, int count)> here = new();
    private readonly Dictionary<(int, int), BlockCoord> trunks = new();   // one to a column, so a tall tree counts once
    private readonly List<BlockCoord> plants = new();

    public void See(string path, int x, int y, int z)
    {
        if (path.StartsWith("log-grown-")) trunks[(x, z)] = new BlockCoord(x, y, z);
        if (path.StartsWith("fruitingbush") || path.StartsWith("mushroom-")) plants.Add(new BlockCoord(x, y, z));
        if (Exploration.ScoutNotes(path) is not { } kind) return;
        here[kind] = here.TryGetValue(kind, out var old) ? (old.pos, old.count + 1) : (new BlockCoord(x, y, z), 1);
    }

    /// <summary>What was seen, with the good places for a camp among it.</summary>
    public IEnumerable<TownFind> Finds(BlockCoord centre, double day) =>
        here.Select(h => new TownFind { Kind = h.Key, Pos = h.Value.pos, Count = h.Value.count, Day = day })
            .Concat(Exploration.CampSites(trunks.Values, plants, centre)
                .Select(c => new TownFind { Kind = c.kind, Pos = c.pos, Count = c.count, Day = day }));
}
