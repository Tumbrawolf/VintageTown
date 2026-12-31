using System;
using System.Collections.Generic;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Walking;

/// <summary>
/// A* over standing places (decisions 313, 314, 318). A place is a cell with two free cells for the body and a
/// support: solid ground below, a ladder, or shallow water. Moves: walk, step up, drop (planned, short), climb,
/// open a door, wade. A person never plans off an edge, into deep water, or onto a hazard.
/// </summary>
public static class Pathfinder
{
    /// <summary>Extra cost of climbing from tilled soil (a little under full height) onto a full block: just over a block, so the walker has to help.</summary>
    const double LowStepExtra = 8.0;
    const double WalkCost = 1.0, StepUpCost = 1.5, DropCost = 1.0, ClimbCost = 2.0, DoorCost = 3.0, WadeCost = 12.0;   // wading is a last resort: a detour of up to ~11 blocks per wet step is preferred to getting wet

    static readonly (int dx, int dz)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>Find a way from start to goal, or to any place within <paramref name="reach"/> cells of it (a chest is not stood in).</summary>
    /// <summary>How wide a berth is given to where something frightening was, and how far up and down it counts.</summary>
    public const int ShyRadius = 20, ShyHeight = 8;

    /// <summary>
    /// The places a walk keeps out of after its walker has fled something there (decision 590). Never where they already stand,
    /// or nearer than that, so there is always a way out.
    /// </summary>
    public static HashSet<BlockCoord> Shy(BlockCoord danger, BlockCoord start)
    {
        var cells = new HashSet<BlockCoord>();
        double away = Math.Sqrt((double)(start.X - danger.X) * (start.X - danger.X) + (double)(start.Z - danger.Z) * (start.Z - danger.Z));
        double r = Math.Min(ShyRadius, away - 1);
        for (int x = -ShyRadius; x <= ShyRadius; x++)
            for (int z = -ShyRadius; z <= ShyRadius; z++)
                if (x * x + z * z <= r * r && r > 0)
                    for (int y = -ShyHeight; y <= ShyHeight; y++) cells.Add(new BlockCoord(danger.X + x, danger.Y + y, danger.Z + z));
        return cells;
    }

    public static WalkPath Find(IWalkWorld w, BlockCoord start, BlockCoord goal, WalkProfile? profile = null,
        int reach = 0, ISet<BlockCoord>? avoid = null)
    {
        profile ??= new WalkProfile();
        var result = new WalkPath();
        if ((w.At(start.X, start.Y, start.Z) & Cell.Water) != 0 && (w.At(start.X, start.Y + 1, start.Z) & Cell.Water) != 0)
        {
            profile = profile.Copy();
            profile.OutOfDepth = true;
        }
        if (!Standable(w, start.X, start.Y, start.Z, profile)) { result.Why = "start is not somewhere a person can stand"; return result; }

        double minCost = Math.Min(WalkCost, WalkCost * profile.RoadFactor);
        // Deep below, the way down is a ladder: count the depth at what climbing it costs, or the search combs the whole surface
        // for a short cut first and runs out (decision 589)
        int depth = start.Y - goal.Y;
        double rise = depth > DeepGoal ? ClimbCost : minCost * 0.5;
        var open = new PriorityQueue<BlockCoord, double>();
        var best = new Dictionary<BlockCoord, double> { [start] = 0 };
        var from = new Dictionary<BlockCoord, (BlockCoord prev, Move move)>();
        open.Enqueue(start, H(start, goal, minCost, rise));
        var closed = new HashSet<BlockCoord>();
        int expanded = 0;
        // A long walk (a far work area, a tree in thick forest) needs a longer search: up to six times the usual
        int limit = profile.MaxNodes * Math.Clamp((Math.Abs(goal.X - start.X) + Math.Abs(goal.Z - start.Z) + (depth > DeepGoal ? depth * 4 : 0)) / 48, 1, 6);

        while (open.Count > 0)
        {
            var cur = open.Dequeue();
            if (!closed.Add(cur)) continue;
            if (Reached(cur, goal, reach)) return Build(result, cur, start, from, best[cur], expanded);
            if (++expanded > limit) { result.Why = "gave up: too far or too tangled"; result.Expanded = expanded; return result; }

            foreach (var (n, move, cost) in Neighbours(w, cur, profile))
            {
                if (closed.Contains(n) || (avoid != null && avoid.Contains(n))) continue;
                double g = best[cur] + cost;
                if (best.TryGetValue(n, out double old) && old <= g) continue;
                best[n] = g; from[n] = (cur, move);
                open.Enqueue(n, g + H(n, goal, minCost, rise));
            }
        }
        result.Why = "no way there"; result.Expanded = expanded;
        return result;
    }

    const int DeepGoal = 16;

    static double H(BlockCoord a, BlockCoord b, double minCost, double rise) =>
        (Math.Abs(a.X - b.X) + Math.Abs(a.Z - b.Z)) * minCost * 0.5 + Math.Abs(a.Y - b.Y) * rise;

    static bool Reached(BlockCoord c, BlockCoord goal, int reach) =>
        Math.Abs(c.X - goal.X) + Math.Abs(c.Z - goal.Z) <= reach && Math.Abs(c.Y - goal.Y) <= (reach > 0 ? 1 : 0) &&
        (reach > 0 || c.Y == goal.Y);

    static WalkPath Build(WalkPath r, BlockCoord end, BlockCoord start, Dictionary<BlockCoord, (BlockCoord prev, Move move)> from, double cost, int expanded)
    {
        var steps = new List<WalkStep>();
        var c = end;
        while (!c.Equals(start)) { var (p, m) = from[c]; steps.Add(new WalkStep(c, m)); c = p; }
        steps.Add(new WalkStep(start, Move.Start));
        steps.Reverse();
        r.Found = true; r.Steps = steps; r.Cost = cost; r.Expanded = expanded;
        return r;
    }

    // ---- What a place is

    static bool Free(Cell c, WalkProfile p) =>
        (c & (Cell.Solid | Cell.Step | Cell.Hazard | Cell.Unloaded | Cell.Blocked)) == 0 &&
        ((c & Cell.Door) == 0 || p.OpensDoors);

    static bool Support(Cell below) => (below & (Cell.Solid | Cell.Step)) != 0 && (below & (Cell.Hazard | Cell.Unloaded)) == 0;

    /// <summary>True if a person can stand with feet at (x, y, z).</summary>
    public static bool Standable(IWalkWorld w, int x, int y, int z, WalkProfile p)
    {
        var feet = w.At(x, y, z); var head = w.At(x, y + 1, z); var below = w.At(x, y - 1, z);
        if (!Free(feet, p) || !Free(head, p)) return false;
        if ((feet & Cell.Ladder) != 0) return p.CanClimb;
        if ((feet & Cell.Water) != 0)
            // Shallow only, with the head out of the water: deep water is never entered
            return p.CanWade && Support(below) && (below & Cell.Water) == 0 && ((head & Cell.Water) == 0 || p.OutOfDepth);
        if ((below & Cell.Water) != 0) return false;
        if ((below & Cell.Ladder) != 0) return p.CanClimb;                      // the top of a ladder
        return Support(below);
    }

    static Move SideMove(Cell feet, Cell head, Cell below)
    {
        if (((feet | head) & Cell.Door) != 0) return Move.Door;
        if ((feet & Cell.Water) != 0) return Move.Wade;
        return Move.Walk;
    }

    static double CostOf(Move m, Cell below, WalkProfile p)
    {
        double c = m switch { Move.Door => DoorCost, Move.Wade => WadeCost, Move.Climb => ClimbCost, _ => WalkCost };
        if ((below & Cell.Road) != 0 && m == Move.Walk) c *= p.RoadFactor;
        return c;
    }

    internal static IEnumerable<(BlockCoord, Move, double)> Neighbours(IWalkWorld w, BlockCoord c, WalkProfile p)
    {
        int x = c.X, y = c.Y, z = c.Z;
        var here = w.At(x, y, z);
        bool onLadder = (here & Cell.Ladder) != 0 || (w.At(x, y - 1, z) & Cell.Ladder) != 0;

        foreach (var (dx, dz) in Sides)
        {
            int nx = x + dx, nz = z + dz;

            // 1. Level
            if (Standable(w, nx, y, nz, p))
            {
                var f = w.At(nx, y, nz); var h = w.At(nx, y + 1, nz); var b = w.At(nx, y - 1, nz);
                var mv = SideMove(f, h, b);
                yield return (new BlockCoord(nx, y, nz), mv, CostOf(mv, b, p));
                continue;
            }

            // 2. Step up (needs room overhead where we stand, and a place to land)
            bool up = false;
            for (int s = 1; s <= p.MaxStepUp && !up; s++)
            {
                if (!Free(w.At(x, y + s + 1, z), p)) break;           // head room to jump
                if (!Standable(w, nx, y + s, nz, p)) continue;
                var f = w.At(nx, y + s, nz); var b = w.At(nx, y + s - 1, nz);
                bool lowStep = (w.At(x, y - 1, z) & Cell.Low) != 0 && (b & Cell.Solid) != 0 && (b & Cell.Low) == 0;
                var mv = SideMove(f, w.At(nx, y + s + 1, nz), b);
                bool easy = (b & Cell.Step) != 0 || (w.At(x, y - 1, z) & Cell.Step) != 0;   // stairs and slabs need no jump
                if (mv == Move.Walk && !easy) mv = Move.StepUp;
                yield return (new BlockCoord(nx, y + s, nz), mv, CostOf(mv, b, p) + (mv == Move.StepUp ? StepUpCost - WalkCost : 0) + (lowStep ? LowStepExtra : 0));
                up = true;
            }
            if (up) continue;

            // 3. Drop: only onto firm ground within MaxDrop, never into a hazard or deep water
            if (!Free(w.At(nx, y, nz), p) || !Free(w.At(nx, y + 1, nz), p)) continue;
            for (int d = 1; d <= p.MaxDrop; d++)
            {
                int ty = y - d;
                var cellAt = w.At(nx, ty, nz);
                if (!Free(cellAt, p) && (cellAt & Cell.Ladder) == 0) break;     // something solid in the way: no landing here
                if (Standable(w, nx, ty, nz, p))
                {
                    var b = w.At(nx, ty - 1, nz);
                    var mv = d == 1 ? SideMove(cellAt, w.At(nx, ty + 1, nz), b) : Move.Drop;
                    double cost = mv == Move.Drop ? DropCost + d : CostOf(mv, b, p);
                    yield return (new BlockCoord(nx, ty, nz), mv, cost);
                    break;
                }
            }
        }

        // 4. Ladders up and down
        if (p.CanClimb)
        {
            var upCell = w.At(x, y + 1, z);
            bool upNext = (upCell & Cell.Ladder) != 0 || ((here & Cell.Ladder) != 0 && Free(upCell, p) && Free(w.At(x, y + 2, z), p));
            // A ladder that starts at head height is taken hold of from below
            if ((onLadder || (upCell & Cell.Ladder) != 0) && upNext && Standable(w, x, y + 1, z, p))
                yield return (new BlockCoord(x, y + 1, z), Move.Climb, ClimbCost);
            var downCell = w.At(x, y - 1, z);
            if ((downCell & Cell.Ladder) != 0 && Standable(w, x, y - 1, z, p))
                yield return (new BlockCoord(x, y - 1, z), Move.Climb, ClimbCost);
        }
    }
}
