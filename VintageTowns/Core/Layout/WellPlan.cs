using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Layout;

/// <summary>
/// The well in the town square (decision 638): water at ground level inside a ring of stone walling, two posts and a small thatch
/// roof. It costs the town nothing. Pure rules.
/// </summary>
public static class WellPlan
{
    /// <summary>The ground kept clear about the water: the well is 3 by 3 with a block to walk round it.</summary>
    public const int Keep = 2;
    private const int Nearest = 4, Farthest = 11;

    public static bool Covers(int wellX, int wellZ, int x, int z, int margin = 1) => Math.Abs(x - wellX) <= margin && Math.Abs(z - wellZ) <= margin;

    /// <summary>Where the water could go, the nearest the middle of the square first, clear of the roads; the very middle is left to walk on.</summary>
    public static IEnumerable<(int x, int z)> Spots(Rect square, IReadOnlyList<Rect> keepOff) =>
        from dx in Enumerable.Range(-Farthest, 2 * Farthest + 1)
        from dz in Enumerable.Range(-Farthest, 2 * Farthest + 1)
        where Math.Max(Math.Abs(dx), Math.Abs(dz)) >= Nearest
        let x = square.MidX + dx
        let z = square.MidZ + dz
        where x - Keep >= square.X && x + Keep <= square.MaxX && z - Keep >= square.Z && z + Keep <= square.MaxZ
        where !keepOff.Any(r => x - Keep <= r.MaxX && x + Keep >= r.X && z - Keep <= r.MaxZ && z + Keep >= r.Z)
        orderby dx * dx + dz * dz, dx, dz
        select (x, z);

    /// <summary>Wells stand at least this far apart.</summary>
    public const int Apart = 24;

    /// <summary>Where a street meets another road: the point where their middle lines cross (decision 652).</summary>
    public static IEnumerable<(int x, int z)> Junctions(IReadOnlyList<Rect> roads) =>
        (from a in roads where a.Width >= a.Depth
         from b in roads where b.Width < b.Depth && a.Overlaps(b, 1)
         select (x: b.MidX, z: a.MidZ)).Distinct();

    /// <summary>
    /// Where a well beside a junction could go, nearest first: in a corner of it, off the paved strip of every road and clear of
    /// what is kept off.
    /// </summary>
    public static IEnumerable<(int x, int z)> Beside((int x, int z) junction, IReadOnlyList<Rect> roads, IReadOnlyList<Rect> keepOff)
    {
        int half = RoadPlan.PavedWidth / 2;
        var paved = roads.Select(r => r.Width >= r.Depth ? new Rect(r.X, r.MidZ - half, r.Width, RoadPlan.PavedWidth)
            : new Rect(r.MidX - half, r.Z, RoadPlan.PavedWidth, r.Depth)).Concat(keepOff).ToList();
        return from dx in Enumerable.Range(-9, 19)
               from dz in Enumerable.Range(-9, 19)
               where Math.Abs(dx) >= half + Keep + 1 && Math.Abs(dz) >= half + Keep + 1
               let x = junction.x + dx
               let z = junction.z + dz
               where !paved.Any(r => x - Keep <= r.MaxX && x + Keep >= r.X && z - Keep <= r.MaxZ && z + Keep >= r.Z)
               orderby dx * dx + dz * dz, dx, dz
               select (x, z);
    }

    /// <summary>Every block of the well but the water, as offsets from the water, which takes the ground block's place.</summary>
    public static IEnumerable<(int dx, int dy, int dz, string code)> Blocks()
    {
        yield return (0, -1, 0, "cobblestone-granite");
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                yield return (dx, 0, dz, "cobblestone-granite");
                string joins = dx == 0 ? "ew" : dz == 0 ? "ns" : (dz < 0 ? "s" : "n") + (dx < 0 ? "e" : "w");
                if (joins == "se") joins = "es";
                yield return (dx, 1, dz, "drystonefence-mixed-" + joins + "-free");
            }
        foreach (int dx in new[] { -1, 1 })
            for (int dy = 2; dy <= 4; dy++)
                yield return (dx, dy, 0, "roughhewnfence-oak-empty-free");
        for (int dx = -1; dx <= 1; dx++)
        {
            yield return (dx, 4, -1, "slantedroofing-thatch-south-free");
            yield return (dx, 4, 1, "slantedroofing-thatch-north-free");
            yield return (dx, 5, 0, "slantedroofingridge-thatch-we-free");
        }
    }
}
