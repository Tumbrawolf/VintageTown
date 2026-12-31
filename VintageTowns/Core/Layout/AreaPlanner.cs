using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Layout;

/// <summary>A work area the town picked for itself, and the height of its ground.</summary>
public record PlannedArea(string Job, Rect Area, int Level);

/// <summary>
/// The town's own farm, digging and forestry areas (decision 428): how many it should have for its people, and where on the land
/// they go. Areas a player marks do not count towards the town's quota; the town only keeps off them. Pure rules.
/// </summary>
public static class AreaPlanner
{
    public const int FarmSide = 9, DigSide = 10, ForestSide = 24;
    /// <summary>Columns of field for each townsperson.</summary>
    public const int FieldPerPerson = 16;
    /// <summary>The most ground between a planned area and the nearest part of the town plan (square, road or lot).</summary>
    public const int MaxGap = 16;
    /// <summary>The pit taken when nothing better is left, and how far out it may then be.</summary>
    public const int SmallDigSide = 6, FarGap = 40;

    /// <summary>The blocks of ground between a rectangle and the nearest of the others (0 when touching).</summary>
    public static int Gap(Rect area, IEnumerable<Rect> others) => others.Select(o =>
        Math.Max(0, Math.Max(Math.Max(o.X - area.MaxX, area.X - o.MaxX), Math.Max(o.Z - area.MaxZ, area.Z - o.MaxZ)) - 1)).DefaultIfEmpty(0).Min();

    /// <summary>Crops the town keeps growing at once: what its people need, and no more (decision 489).</summary>
    public static int PlotsWanted(int people) => Math.Max(0, people) * FieldPerPerson;

    /// <summary>Plots of other crops the town keeps growing besides its food (decision 553).</summary>
    public static int OtherPlotsWanted(int people) => Math.Max(0, people) * 4;

    /// <summary>Plots of food ground a field of this size has, the rest being kept for other crops.</summary>
    public static int FoodPlots(int width, int depth) => width * (depth - Farming.OtherRows(depth));

    /// <param name="marked">Columns of field the player has marked: the town only picks fields for what those don't cover.</param>
    public static int Quota(string job, int people, int marked = 0) => people <= 0 ? 0 : job switch
    {
        WorkAreas.Farm => Math.Min(8, (Math.Max(0, PlotsWanted(people) - marked * FoodPlots(FarmSide, FarmSide) / (FarmSide * FarmSide))
            + FoodPlots(FarmSide, FarmSide) - 1) / FoodPlots(FarmSide, FarmSide)),
        WorkAreas.Digging => Math.Min(3, (people + 11) / 12),
        WorkAreas.Forestry => Math.Min(2, (people + 9) / 10),
        _ => 0,
    };

    public static readonly string[] Planned = { WorkAreas.Farm, WorkAreas.Digging, WorkAreas.Forestry };

    /// <summary>
    /// The areas still missing from the quota, given how many of each the town has planned already. <paramref name="taken"/> is
    /// everything to keep off; <paramref name="refused"/> are places a player took an area away from. Each area lies within
    /// <see cref="MaxGap"/> of <paramref name="plan"/>, the town's square, roads and lots (all that is taken, if not said).
    /// </summary>
    public static List<PlannedArea> Plan(LandMap map, (int x, int z) centre, IReadOnlyList<Rect> taken, IReadOnlyDictionary<string, int> have,
        int people, IReadOnlyList<(int x, int z)>? refused = null, IReadOnlyList<Rect>? plan = null, int marked = 0,
        IReadOnlyDictionary<string, IReadOnlyList<Rect>>? slots = null)
    {
        var near = plan ?? taken;
        var used = taken.ToList();
        var result = new List<PlannedArea>();
        foreach (var job in Planned)
            for (int n = have.GetValueOrDefault(job); n < Quota(job, people, marked); n++)
            {
                var found = slots == null ? Best(map, job, centre, near, used, refused) : InYards(map, job, slots[job], used, refused);
                // Fields are what the town eats, and pits are where its floors come from: with no yard fit for one, any dry, clear ground
                // by the plan will do, level first (decisions 561 and 567)
                if (found == null && slots != null && job is WorkAreas.Farm or WorkAreas.Digging)
                    found = Best(map, job, centre, near, used, refused) ?? Best(map, job, centre, near, used, refused, rough: 3);
                // Soil the town must have: failing all else, a small pit, on rougher ground and farther out, will do
                if (found == null && job == WorkAreas.Digging)
                    found = Best(map, job, centre, near, used, refused, rough: 5, small: SmallDigSide, maxGap: FarGap);
                if (found == null) break;
                result.Add(found);
                used.Add(found.Area);
            }
        return result;
    }

    private static PlannedArea? Best(LandMap map, string job, (int x, int z) centre, IReadOnlyList<Rect> near, List<Rect> used, IReadOnlyList<(int x, int z)>? refused, int rough = 0, int small = 0, int maxGap = MaxGap)
    {
        int side = small > 0 ? small : job == WorkAreas.Farm ? FarmSide : job == WorkAreas.Digging ? DigSide : ForestSide;
        int margin = job == WorkAreas.Digging ? 5 : 3;   // pits keep well off roads and buildings
        PlannedArea? best = null;
        double bestScore = double.MaxValue;
        for (int z = map.MinZ; z + side - 1 <= map.MaxZ; z += 3)
            for (int x = map.MinX; x + side - 1 <= map.MaxX; x += 3)
            {
                var area = new Rect(x, z, side, side);
                if (used.Any(u => u.Overlaps(area, margin)) || refused?.Any(r => area.Contains(r.x, r.z)) == true) continue;
                int gap = Gap(area, near);
                if (gap > maxGap) continue;
                var fit = map.Fit(x, z, side, side);
                if (!fit.AllKnown || fit.Built > 0 || fit.Ruins > 0) continue;
                double away = Math.Sqrt(Math.Pow(area.MidX - centre.x, 2) + Math.Pow(area.MidZ - centre.z, 2));
                // Close against the plan above all; then what suits the work
                if (fit.Wet > 0 || fit.Filled > 0 || fit.Range > (rough > 0 ? rough : job == WorkAreas.Farm ? 1 : 2) || !AllSoil(map, area)) continue;
                double score = gap * 4 + away * 0.5;
                if (job == WorkAreas.Forestry) score += fit.LevelCost * 0.1 - fit.Trees * 0.2;   // bare ground is planted up
                else
                {
                    if (fit.Trees > 0) continue;
                    bool water = Water(map, area, job == WorkAreas.Farm ? 4 : 3);
                    if (job == WorkAreas.Digging && water) continue;   // a pit beside water floods
                    score += fit.LevelCost * (job == WorkAreas.Farm ? 1 : 0.5) - (water ? 10 : 0);
                }
                if (score < bestScore) { bestScore = score; best = new PlannedArea(job, area, fit.Level); }
            }
        return best;
    }

    /// <summary>
    /// The first of the town's planned yards that will do (decision 522): level ones first, then rougher ones. Nothing is put
    /// anywhere but a yard.
    /// </summary>
    public static PlannedArea? InYards(LandMap map, string job, IReadOnlyList<Rect> yards, IReadOnlyList<Rect> used, IReadOnlyList<(int x, int z)>? refused = null)
    {
        for (int rough = job == WorkAreas.Farm ? 1 : 2; rough <= 3; rough++)
            foreach (var area in yards)
            {
                if (used.Any(u => u.Overlaps(area, 2)) || refused?.Any(r => area.Contains(r.x, r.z)) == true) continue;
                if (area.X < map.MinX || area.Z < map.MinZ || area.MaxX > map.MaxX || area.MaxZ > map.MaxZ) continue;
                var fit = map.Fit(area.X, area.Z, area.Width, area.Depth);
                if (!fit.AllKnown || fit.Built > 0 || fit.Ruins > 0 || fit.Wet > 0 || fit.Filled > 0 || fit.Range > rough || !AllSoil(map, area)) continue;
                if (job != WorkAreas.Forestry && fit.Trees > 0) continue;
                if (job == WorkAreas.Digging && Water(map, area, 3)) continue;
                return new PlannedArea(job, area, fit.Level);
            }
        return null;
    }

    /// <summary>How many of the yards are ruled out by each thing, so a town left without fields says why.</summary>
    public static string WhyNot(LandMap map, IReadOnlyList<Rect> yards, IReadOnlyList<Rect> used)
    {
        var count = new SortedDictionary<string, int>();
        foreach (var area in yards)
        {
            string why;
            if (used.Any(u => u.Overlaps(area, 2))) why = "taken";
            else if (area.X < map.MinX || area.Z < map.MinZ || area.MaxX > map.MaxX || area.MaxZ > map.MaxZ) why = "too far";
            else
            {
                var fit = map.Fit(area.X, area.Z, area.Width, area.Depth);
                why = !fit.AllKnown ? "land not seen" : fit.Built > 0 || fit.Ruins > 0 ? "built on" : fit.Wet > 0 || fit.Filled > 0 ? "water"
                    : fit.Range > 3 ? "too steep" : !AllSoil(map, area) ? "not all soil" : fit.Trees > 0 ? "trees" : "fine";
            }
            count[why] = count.GetValueOrDefault(why) + 1;
        }
        return yards.Count + " yards: " + string.Join(", ", count.Select(c => c.Value + " " + c.Key));
    }

    private static bool AllSoil(LandMap map, Rect r)
    {
        for (int z = r.Z; z <= r.MaxZ; z++)
            for (int x = r.X; x <= r.MaxX; x++)
                if (map.At(x, z).Ground != Ground.Soil) return false;
        return true;
    }

    private static bool Water(LandMap map, Rect r, int reach)
    {
        for (int z = r.Z - reach; z <= r.MaxZ + reach; z++)
            for (int x = r.X - reach; x <= r.MaxX + reach; x++)
                if (map.At(x, z).Wet) return true;
        return false;
    }
}
