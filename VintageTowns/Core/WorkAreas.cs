using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>A rectangular work area between two corner markers, from bedrock to sky.</summary>
public record WorkArea(string Job, int MinX, int MinZ, int MaxX, int MaxZ, BlockCoord CornerA, BlockCoord CornerB)
{
    /// <summary>Whether marker posts stand on the two corners (not for areas set with the surveyor's stick).</summary>
    public bool Posts { get; init; } = true;

    /// <summary>Whether the town picked this area for itself.</summary>
    public bool Planned { get; init; }

    public int Width => MaxX - MinX + 1;
    public int Depth => MaxZ - MinZ + 1;
    public bool Contains(int x, int z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;
    public override string ToString() => $"{Width} x {Depth} from {CornerA} to {CornerB}";
}

/// <summary>
/// Turns corner markers into work areas. Markers of the same job pair up with the nearest
/// unpaired marker of that job (closest pairs first); a marker with no partner within
/// <see cref="MaxSide"/> blocks stays unpaired and marks nothing.
/// </summary>
public static class WorkAreas
{
    public const string Forestry = "forestry";
    public const string Farm = "farm";
    public const string Gathering = "gathering";
    public const string Digging = "digging";
    public const string Storage = "storage";

    public static readonly string[] AllJobs = { Forestry, Farm, Gathering, Digging, Storage };

    /// <summary>Largest side of an area, in blocks.</summary>
    public const int MaxSide = 64;

    /// <summary>How far (horizontally) from a town's center a marker may be to belong to it.</summary>
    public static int MarkerReach = 320;   // set from the town settings (decision 421)

    public static (List<WorkArea> areas, List<WorkMarker> unpaired) Pair(IEnumerable<WorkMarker> markers, string job)
    {
        var all = markers.Where(m => m.Job == job).ToList();
        var areas = new List<WorkArea>();
        // Corners set with the surveyor's stick say which belongs to which
        foreach (var pair in all.Where(m => m.Area > 0).GroupBy(m => m.Area).Where(g => g.Count() == 2))
        {
            BlockCoord a = pair.First().Pos, b = pair.Last().Pos;
            areas.Add(new WorkArea(job, Math.Min(a.X, b.X), Math.Min(a.Z, b.Z), Math.Max(a.X, b.X), Math.Max(a.Z, b.Z), a, b) { Posts = false, Planned = pair.All(m => m.Planned) });
        }
        var list = all.Where(m => m.Area == 0).ToList();
        var candidates = new List<(int i, int j, long d)>();
        for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
            {
                var a = list[i].Pos;
                var b = list[j].Pos;
                int dx = Math.Abs(a.X - b.X), dz = Math.Abs(a.Z - b.Z);
                if (dx + 1 > MaxSide || dz + 1 > MaxSide) continue;
                candidates.Add((i, j, (long)dx * dx + (long)dz * dz));
            }

        var used = new HashSet<int>();
        foreach (var (i, j, _) in candidates.OrderBy(c => c.d).ThenBy(c => c.i).ThenBy(c => c.j))
        {
            if (used.Contains(i) || used.Contains(j)) continue;
            used.Add(i);
            used.Add(j);
            var a = list[i].Pos;
            var b = list[j].Pos;
            areas.Add(new WorkArea(job, Math.Min(a.X, b.X), Math.Min(a.Z, b.Z), Math.Max(a.X, b.X), Math.Max(a.Z, b.Z), a, b));
        }

        var unpaired = list.Where((_, idx) => !used.Contains(idx)).ToList();
        return (areas, unpaired);
    }
}
