using System;
using System.Collections.Generic;
using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>
/// The ground round a building (decision 425): a level yard two blocks wide, and a path one block wide from each door to the road or the
/// square, stepping at most one block at a time. Pure rules.
/// </summary>
public static class Grounds
{
    public const int YardWidth = 2;
    /// <summary>The most a building, its yard or its path is raised or cut into a slope (decision 426).</summary>
    public const int Foundation = 8;
    /// <summary>A drop or rise this big beside the yard is held by a retaining wall; less is a step.</summary>
    public const int WallFrom = 2;

    public enum Work { None, Pave, Wall }

    /// <summary>
    /// What one column round a building needs (distance 1 to 3 from the walls). Ring 2 over a drop is the retaining wall itself, raised
    /// to the floor; ring 3 is only touched where the ground stands high above the floor, and its face becomes wall.
    /// </summary>
    public static (Work work, int height) Column(int floor, int ground, int ring)
    {
        if (ring > YardWidth) return ground - floor >= WallFrom ? (Work.Wall, floor) : (Work.None, ground);
        if (ring == YardWidth && floor - ground >= WallFrom) return (Work.Wall, floor);
        return (Work.Pave, YardHeight(floor, ground, ring));
    }
    private static readonly (int x, int z)[] Steps = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>The columns round a building, each with its distance from the walls (1 or 2).</summary>
    public static IEnumerable<(int x, int z, int ring)> Yard(Rect r, int width = YardWidth)
    {
        for (int z = r.Z - width; z <= r.MaxZ + width; z++)
            for (int x = r.X - width; x <= r.MaxX + width; x++)
            {
                int ring = Math.Max(Math.Max(r.X - x, x - r.MaxX), Math.Max(r.Z - z, z - r.MaxZ));
                if (ring >= 1) yield return (x, z, ring);
            }
    }

    /// <summary>A yard column's height: the floor's next to the wall; further out, one step towards the ground as it lies.</summary>
    public static int YardHeight(int floor, int ground, int ring) => ring <= 1 || Math.Abs(ground - floor) >= WallFrom ? floor : floor + Math.Sign(ground - floor);

    /// <summary>
    /// The shortest way from <paramref name="start"/> to a column that is <paramref name="goal"/>, through columns that are
    /// <paramref name="open"/>. The goal column is the last one. Null when there is none within <paramref name="most"/> steps.
    /// </summary>
    public static List<(int x, int z)>? Path((int x, int z) start, Func<int, int, bool> goal, Func<int, int, bool> open, int most = 96)
    {
        var from = new Dictionary<(int, int), (int, int)> { [start] = start };
        var queue = new Queue<((int x, int z) at, int steps)>();
        queue.Enqueue((start, 0));
        while (queue.Count > 0)
        {
            var (at, steps) = queue.Dequeue();
            if (goal(at.x, at.z))
            {
                var path = new List<(int, int)> { at };
                while (from[path[^1]] != path[^1]) path.Add(from[path[^1]]);
                path.Reverse();
                return path;
            }
            if (steps >= most) continue;
            foreach (var (dx, dz) in Steps)
            {
                var next = (x: at.x + dx, z: at.z + dz);
                if (from.ContainsKey(next) || !(goal(next.x, next.z) || open(next.x, next.z))) continue;
                from[next] = at;
                queue.Enqueue((next, steps + 1));
            }
        }
        return null;
    }

    /// <summary>
    /// The height of each column of a path: as close to the ground as it can be while starting level with the floor (the first two,
    /// which lie in the yard), ending at the road's height and never stepping more than one block. Where the way is too short to step
    /// down (or up) in, there is one face at the yard's edge instead, to be climbed by ladder (see <see cref="Ladder"/>).
    /// </summary>
    public static int[] Heights(IReadOnlyList<int> ground, int floor, int road)
    {
        int n = ground.Count;
        var h = new int[n];
        if (n == 0) return h;
        bool steep = n > YardWidth && Math.Abs(road - floor) > n - YardWidth;
        for (int i = 0; i < n; i++)
            h[i] = i < YardWidth ? floor : steep && i == YardWidth ? ground[i] : Math.Clamp(ground[i], h[i - 1] - 1, h[i - 1] + 1);
        h[n - 1] = road;
        for (int i = n - 2; i >= (steep ? YardWidth : 0); i--) h[i] = Math.Clamp(h[i], h[i + 1] - 1, h[i + 1] + 1);
        return h;
    }

    /// <summary>
    /// Where a path needs a ladder: between two columns more than a block apart. The ladder stands in the lower one (<c>at</c>), against
    /// the higher (<c>against</c>), from just above <c>low</c> up to <c>high</c>.
    /// </summary>
    public static IEnumerable<(int at, int against, int low, int high)> Ladder(IReadOnlyList<int> h)
    {
        for (int i = 1; i < h.Count; i++)
        {
            if (h[i] - h[i - 1] > 1) yield return (i - 1, i, h[i - 1], h[i]);
            else if (h[i - 1] - h[i] > 1) yield return (i, i - 1, h[i], h[i - 1]);
        }
    }
}
