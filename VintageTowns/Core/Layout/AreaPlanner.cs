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
    public const int FieldPerPerson = 12;

    public static int Quota(string job, int people) => people <= 0 ? 0 : job switch
    {
        WorkAreas.Farm => Math.Min(6, (people * FieldPerPerson + FarmSide * FarmSide - 1) / (FarmSide * FarmSide)),
        WorkAreas.Digging => Math.Min(3, (people + 11) / 12),
        WorkAreas.Forestry => Math.Min(2, (people + 9) / 10),
        _ => 0,
    };

    public static readonly string[] Planned = { WorkAreas.Farm, WorkAreas.Digging, WorkAreas.Forestry };

    /// <summary>
    /// The areas still missing from the quota, given how many of each the town has planned already. <paramref name="taken"/> is
    /// everything to keep off; <paramref name="refused"/> are places a player took an area away from.
    /// </summary>
    public static List<PlannedArea> Plan(LandMap map, (int x, int z) centre, IReadOnlyList<Rect> taken, IReadOnlyDictionary<string, int> have,
        int people, IReadOnlyList<(int x, int z)>? refused = null)
    {
        var used = taken.ToList();
        var result = new List<PlannedArea>();
        foreach (var job in Planned)
            for (int n = have.GetValueOrDefault(job); n < Quota(job, people); n++)
            {
                if (Best(map, job, centre, used, refused) is not { } found) break;
                result.Add(found);
                used.Add(found.Area);
            }
        return result;
    }

    private static PlannedArea? Best(LandMap map, string job, (int x, int z) centre, List<Rect> used, IReadOnlyList<(int x, int z)>? refused)
    {
        int side = job == WorkAreas.Farm ? FarmSide : job == WorkAreas.Digging ? DigSide : ForestSide;
        int margin = job == WorkAreas.Digging ? 5 : 3;   // pits keep well off roads and buildings
        PlannedArea? best = null;
        double bestScore = double.MaxValue;
        for (int z = map.MinZ; z + side - 1 <= map.MaxZ; z += 3)
            for (int x = map.MinX; x + side - 1 <= map.MaxX; x += 3)
            {
                var area = new Rect(x, z, side, side);
                if (used.Any(u => u.Overlaps(area, margin)) || refused?.Any(r => area.Contains(r.x, r.z)) == true) continue;
                var fit = map.Fit(x, z, side, side);
                if (!fit.AllKnown || fit.Built > 0 || fit.Ruins > 0) continue;
                double away = Math.Sqrt(Math.Pow(area.MidX - centre.x, 2) + Math.Pow(area.MidZ - centre.z, 2));
                double score;
                if (job == WorkAreas.Forestry)
                {
                    if (fit.Trees < 20) continue;
                    score = away - fit.Trees * 0.2;
                }
                else
                {
                    if (fit.Wet > 0 || fit.Filled > 0 || fit.Trees > 0 || fit.Range > (job == WorkAreas.Farm ? 1 : 2) || !AllSoil(map, area)) continue;
                    bool water = Water(map, area, job == WorkAreas.Farm ? 4 : 3);
                    if (job == WorkAreas.Digging && water) continue;   // a pit beside water floods
                    score = away + fit.LevelCost * (job == WorkAreas.Farm ? 2 : 0.5) - (water ? 30 : 0);
                }
                if (score < bestScore) { bestScore = score; best = new PlannedArea(job, area, fit.Level); }
            }
        return best;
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
