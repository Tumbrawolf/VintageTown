using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>Ledges people keep falling off (decision 649): counted by place, and dealt with once.</summary>
public static class Ledges
{
    /// <summary>Falls at one place before the town does something about it.</summary>
    public const int Falls = 3;

    /// <summary>A smaller drop can be stepped back up without help.</summary>
    public const int Drop = 2;

    public static string Key(BlockCoord top, BlockCoord foot) => $"{top.X},{top.Z}>{foot.X},{foot.Z}";

    /// <summary>Counts a fall; true once it has happened often enough and the place has not been dealt with.</summary>
    public static bool Count(IDictionary<string, int> falls, string key)
    {
        int had = falls.TryGetValue(key, out int n) ? n : 0;
        if (had < 0) return false;
        falls[key] = had + 1;
        return had + 1 >= Falls;
    }

    public static void Done(IDictionary<string, int> falls, string key) => falls[key] = -1;

    /// <summary>
    /// The sides of the foot column that face back towards where they fell from, the more direct first: 0 north, 1 east, 2 south,
    /// 3 west. A ladder hangs on one of these.
    /// </summary>
    public static List<int> Sides(BlockCoord foot, BlockCoord top)
    {
        int dx = top.X - foot.X, dz = top.Z - foot.Z;
        var sides = new List<(int side, int far)>();
        if (dx != 0) sides.Add((dx > 0 ? 1 : 3, Math.Abs(dx)));
        if (dz != 0) sides.Add((dz > 0 ? 2 : 0, Math.Abs(dz)));
        return sides.OrderByDescending(s => s.far).Select(s => s.side).ToList();
    }
}
