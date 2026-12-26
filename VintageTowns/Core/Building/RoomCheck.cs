using System;
using System.Collections.Generic;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Building;

/// <summary>
/// Our own enclosed-room check (decision 91): spread out from the bed until walls stop it. The game says a crude door does not seal a
/// room; here any door, open or shut, and any roofing is a wall (the caller decides what is one). Pure rules.
/// </summary>
public static class RoomCheck
{
    /// <summary>How far the air may spread from the bed each way before it counts as out of doors.</summary>
    public const int Reach = 14;

    private static readonly (int x, int y, int z)[] Steps = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };

    /// <summary>
    /// Whether the room round <paramref name="start"/> is closed. <paramref name="wall"/> says whether the step from one cell to its
    /// neighbour is stopped, or null when that cannot be told (not loaded). Null result: cannot be told. When open, <c>leak</c> is where
    /// the air got to.
    /// </summary>
    public static (bool? enclosed, BlockCoord leak) Check(BlockCoord start, Func<BlockCoord, BlockCoord, bool?> wall)
    {
        var seen = new HashSet<(int, int, int)> { (start.X, start.Y, start.Z) };
        var queue = new Queue<BlockCoord>();
        queue.Enqueue(start);
        bool unknown = false;
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var (dx, dy, dz) in Steps)
            {
                var next = new BlockCoord(at.X + dx, at.Y + dy, at.Z + dz);
                if (seen.Contains((next.X, next.Y, next.Z))) continue;
                bool? stopped = wall(at, next);
                if (stopped == null) { unknown = true; continue; }
                if (stopped == true) continue;
                if (Math.Abs(next.X - start.X) > Reach || Math.Abs(next.Y - start.Y) > Reach || Math.Abs(next.Z - start.Z) > Reach) return (false, next);
                seen.Add((next.X, next.Y, next.Z));
                queue.Enqueue(next);
            }
        }
        return (unknown ? null : true, start);
    }
}
