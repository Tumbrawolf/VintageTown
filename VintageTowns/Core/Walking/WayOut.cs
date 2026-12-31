using System;
using System.Collections.Generic;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Walking;

/// <summary>What someone shut in can change around them.</summary>
public interface IDigWorld : IWalkWorld
{
    /// <summary>Natural ground they are able to break, with nothing that would pour in behind it.</summary>
    bool CanDig(int x, int y, int z);
    /// <summary>Empty enough to put a block in.</summary>
    bool CanPlace(int x, int y, int z);
}

/// <summary>One step of a way out: blocks to break, then a block to set down, then where to stand.</summary>
public record OutStep(BlockCoord Pos, List<BlockCoord> Dig, BlockCoord? Place);

/// <summary>
/// Finds a way out for someone who cannot walk home (decision 592): a stair dug through natural ground, or, with blocks to
/// spare, steps and pillars built up. It only ever goes level or up, so it never digs away what an earlier step stands on.
/// </summary>
public static class WayOut
{
    const int Pocket = 3000, Tries = 12;
    const double StepCost = 1.5, DigCost = 3, PlaceCost = 4, ClimbWeight = 9;
    static readonly (int dx, int dz)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>Everywhere that can be walked to from here, up to a limit.</summary>
    static void Reach(IWalkWorld w, BlockCoord from, WalkProfile p, HashSet<BlockCoord> into)
    {
        if (!into.Add(from)) return;
        var open = new Queue<BlockCoord>();
        open.Enqueue(from);
        for (int seen = 0; open.Count > 0 && seen < Pocket; seen++)
            foreach (var (n, _, _) in Pathfinder.Neighbours(w, open.Dequeue(), p))
                if (into.Add(n)) open.Enqueue(n);
    }

    static bool Empty(IWalkWorld w, BlockCoord c) =>
        (w.At(c.X, c.Y, c.Z) & (Cell.Solid | Cell.Step | Cell.Door | Cell.Hazard | Cell.Unloaded | Cell.Blocked | Cell.Water)) == 0;

    /// <summary>
    /// The cheapest way from <paramref name="start"/> to somewhere <paramref name="wayHome"/> accepts, breaking what may be
    /// broken and placing up to <paramref name="blocks"/> blocks. Null when there is none within reach. It looks first toward
    /// <paramref name="level"/>, the height of the land above.
    /// </summary>
    public static List<OutStep>? Plan(IDigWorld w, BlockCoord start, int blocks, Func<BlockCoord, bool> wayHome, int level, WalkProfile? profile = null, int maxNodes = 20000)
    {
        profile ??= new WalkProfile();
        var known = new HashSet<BlockCoord>();
        Reach(w, start, profile, known);
        var open = new PriorityQueue<BlockCoord, double>();
        var best = new Dictionary<BlockCoord, double> { [start] = 0 };
        var placed = new Dictionary<BlockCoord, int> { [start] = 0 };
        var from = new Dictionary<BlockCoord, (BlockCoord prev, OutStep step)>();
        var closed = new HashSet<BlockCoord>();
        open.Enqueue(start, 0);
        int tries = 0;

        while (open.Count > 0 && closed.Count < maxNodes)
        {
            var cur = open.Dequeue();
            if (!closed.Add(cur)) continue;
            if (!known.Contains(cur) && Pathfinder.Standable(w, cur.X, cur.Y, cur.Z, profile))
            {
                if (wayHome(cur)) return Build(from, cur, start);
                if (++tries >= Tries) return null;
                Reach(w, cur, profile, known);   // another pocket with no way out: don't ask about it again
            }

            void Offer(OutStep step, double cost, int used)
            {
                var n = step.Pos;
                if (closed.Contains(n)) return;
                double g = best[cur] + cost;
                if (best.TryGetValue(n, out double old) && old <= g) return;
                best[n] = g; placed[n] = used; from[n] = (cur, step);
                open.Enqueue(n, g + ClimbWeight * Math.Max(0, level - n.Y));
            }

            int have = placed[cur];
            foreach (var (n, _, cost) in Pathfinder.Neighbours(w, cur, profile)) Offer(new OutStep(n, new List<BlockCoord>(), null), cost, have);

            var over = new BlockCoord(cur.X, cur.Y + 2, cur.Z);
            foreach (var (dx, dz) in Sides)
                foreach (int up in new[] { 0, 1 })
                {
                    var to = new BlockCoord(cur.X + dx, cur.Y + up, cur.Z + dz);
                    var dig = new List<BlockCoord>();
                    bool ok = true;
                    foreach (var cell in up == 0 ? new[] { to, new BlockCoord(to.X, to.Y + 1, to.Z) } : new[] { over, to, new BlockCoord(to.X, to.Y + 1, to.Z) })
                    {
                        if (Empty(w, cell)) continue;
                        if (!w.CanDig(cell.X, cell.Y, cell.Z)) { ok = false; break; }
                        dig.Add(cell);
                    }
                    if (!ok) continue;
                    var under = new BlockCoord(to.X, to.Y - 1, to.Z);
                    BlockCoord? place = null;
                    var support = w.At(under.X, under.Y, under.Z);
                    if ((support & (Cell.Solid | Cell.Step)) == 0 || (support & Cell.Hazard) != 0)
                    {
                        if (have >= blocks || !w.CanPlace(under.X, under.Y, under.Z)) continue;
                        place = under;
                    }
                    Offer(new OutStep(to, dig, place), StepCost + DigCost * dig.Count + (place == null ? 0 : PlaceCost), have + (place == null ? 0 : 1));
                }

            // Straight up: jump, and put a block where they stood
            if (have < blocks && w.CanPlace(cur.X, cur.Y, cur.Z) && (Empty(w, over) || w.CanDig(over.X, over.Y, over.Z)))
                Offer(new OutStep(new BlockCoord(cur.X, cur.Y + 1, cur.Z), Empty(w, over) ? new List<BlockCoord>() : new List<BlockCoord> { over }, cur),
                    StepCost + PlaceCost + (Empty(w, over) ? 0 : DigCost), have + 1);
        }
        return null;
    }

    static List<OutStep> Build(Dictionary<BlockCoord, (BlockCoord prev, OutStep step)> from, BlockCoord end, BlockCoord start)
    {
        var steps = new List<OutStep>();
        for (var c = end; !c.Equals(start); c = from[c].prev) steps.Add(from[c].step);
        steps.Reverse();
        return steps;
    }
}
