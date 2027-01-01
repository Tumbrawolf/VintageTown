using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Layout;

/// <summary>Picks the best ground for a new town near a point (decision 532): flat, dry, soil, nobody else's blocks, trees within a woodcutter's reach (decision 533), not far off.</summary>
public static class TownSite
{
    /// <summary>How far from the point is looked, and how much land round a spot is judged.</summary>
    public const int Reach = 96, Around = 32;
    /// <summary>How far trees are looked for round a spot, where the town would start, and how many sampled tree columns are plenty.</summary>
    public const int Timber = 96, TimberFrom = 40, TimberWanted = 40;
    private const int Step = 8, Half = LayoutPlanner.SquareSize / 2;

    /// <summary>How far round a spot the ground for the layout, and for fields and digging, is looked over.</summary>
    public const int PlanRadius = 64, AreaRadius = 96;
    /// <summary>The fewest building lots a town can grow on.</summary>
    public const int FewestLots = 6;

    /// <summary>The middle of the best spot; null when nowhere near is fit.</summary>
    public static (int x, int z)? Best(LandMap map, int px, int pz) => Ranked(map, px, pz, 1) is { Count: > 0 } found ? found[0] : null;

    /// <summary>The best spots, best first, no two of them closer than a square's width.</summary>
    public static List<(int x, int z)> Ranked(LandMap map, int px, int pz, int count)
    {
        var scored = new List<(double score, int x, int z)>();
        for (int z = pz - Reach; z <= pz + Reach; z += Step)
            for (int x = px - Reach; x <= px + Reach; x += Step)
            {
                var square = map.Fit(x - Half, z - Half, LayoutPlanner.SquareSize, LayoutPlanner.SquareSize);
                if (!square.AllKnown || square.Built > 0 || square.Ruins > 0 || square.Wet > 25) continue;
                var round = map.Fit(x - Around, z - Around, Around * 2 + 1, Around * 2 + 1);
                if (!round.AllKnown) continue;
                int hard = 0;
                for (int dz = -Half; dz <= Half; dz++)
                    for (int dx = -Half; dx <= Half; dx++)
                        if (map.At(x + dx, z + dz).Ground != Ground.Soil) hard++;
                double far = Math.Sqrt((double)(x - px) * (x - px) + (double)(z - pz) * (z - pz));
                double score = square.LevelCost * 3 + round.LevelCost + square.Wet * 8 + round.Wet * 2 + round.Deep * 6
                               + square.Trees + round.Trees * 0.2 + round.Built * 20 + hard * 3 + far * 3;
                score += Math.Max(0, TimberWanted - TreesInReach(map, x, z)) * 15;
                scored.Add((score, x, z));
            }
        var spots = new List<(int x, int z)>();
        foreach (var (_, x, z) in scored.OrderBy(s => s.score))
        {
            if (spots.Count >= count) break;
            if (spots.All(s => Math.Abs(s.x - x) >= LayoutPlanner.SquareSize || Math.Abs(s.z - z) >= LayoutPlanner.SquareSize)) spots.Add((x, z));
        }
        return spots;
    }

    /// <summary>
    /// Whether a town planned on this spot would have room to build, somewhere to grow food and somewhere to dig (decision 645). It asks the
    /// same planners a founded town uses, so that what passes here is what the town will find.
    /// </summary>
    public static bool Viable(ILandSource land, int x, int z, int people, out string why)
    {
        var near = new LandMap(x, z, PlanRadius);
        near.Build(land);
        if (SoilPlots.SoilColumns(near, x, z, PlanRadius) < SoilPlots.FewestSoil) { why = "too little soil"; return false; }
        var layout = LayoutPlanner.Plan(near, x, z);
        if (!layout.Valid) { why = "no room for a square and streets"; return false; }
        if (layout.Civic == null || layout.Lots.Count < FewestLots) { why = "too little level ground to build on"; return false; }

        var plan = new List<Rect> { layout.Square };
        plan.AddRange(layout.RoadArms);
        plan.AddRange(layout.Lots.Select(l => l.Area));
        if (layout.Civic is { } civic) plan.Add(civic);
        var taken = plan.ToList();
        taken.Add(Districts.KilnYard(layout));
        var wide = new LandMap(layout.Square.MidX, layout.Square.MidZ, AreaRadius);
        wide.Build(land);
        var areas = AreaPlanner.Plan(wide, (layout.Square.MidX, layout.Square.MidZ), taken, new Dictionary<string, int>(), people, null, plan, 0,
            Districts.For(layout));
        if (areas.All(a => a.Job != WorkAreas.Farm)) { why = "nowhere for a field"; return false; }
        if (areas.All(a => a.Job != WorkAreas.Digging)) { why = "nowhere to dig"; return false; }
        why = $"field at {areas.First(a => a.Job == WorkAreas.Farm).Area}, digging at {areas.First(a => a.Job == WorkAreas.Digging).Area}, {layout.Lots.Count} lots";
        return true;
    }

    /// <summary>
    /// The middles of the stretches of land to look over, out to <paramref name="furthest"/> blocks, nearest first. Each is
    /// searched <see cref="Reach"/> blocks each way, so they stand twice that apart.
    /// </summary>
    public static List<(int x, int z)> Stretches(int px, int pz, int furthest)
    {
        int step = Reach * 2, rings = furthest / step;
        var found = new List<(int x, int z, long d)>();
        for (int i = -rings; i <= rings; i++)
            for (int j = -rings; j <= rings; j++)
            {
                long d = (long)i * i + (long)j * j;
                if (d * step * step <= (long)furthest * furthest) found.Add((px + i * step, pz + j * step, d));
            }
        return found.OrderBy(f => f.d).ThenBy(f => f.z).ThenBy(f => f.x).Select(f => (f.x, f.z)).ToList();
    }

    /// <summary>Tree columns outside the middle of town but within a woodcutter's walk, every fourth one looked at.</summary>
    private static int TreesInReach(LandMap map, int x, int z)
    {
        int trees = 0;
        for (int dz = -Timber; dz <= Timber; dz += 4)
            for (int dx = -Timber; dx <= Timber; dx += 4)
            {
                int d2 = dx * dx + dz * dz;
                if (d2 < TimberFrom * TimberFrom || d2 > Timber * Timber) continue;
                var c = map.At(x + dx, z + dz);
                if (c.Known && (c.Cover & Cover.Tree) != 0) trees++;
            }
        return trees;
    }
}
