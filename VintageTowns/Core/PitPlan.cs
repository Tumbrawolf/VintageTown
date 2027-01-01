using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

public enum PitUse { Farm, Store }

/// <summary>What a used-up dig pit becomes (decision 449): a field in the bottom when it is big enough, else a roofed store.</summary>
public static class PitPlan
{
    public const int FarmSide = 7;
    public const double SoilNeeded = 0.6;

    public static string Key(int minX, int minZ) => minX + "," + minZ;

    /// <summary>
    /// Whether a pit with nothing left to dig was hardly dug at all, so that there is no hollow worth using (decision 647).
    /// Heights alone mislead on rough rock, where low ground looks dug; <paramref name="digs"/> is what the town took out,
    /// where that was counted.
    /// </summary>
    public static bool Barely(int lowColumns, int columns, int? digs) => lowColumns * 2 < columns || digs is { } n && n * 2 < columns;

    public static PitUse Choose(int width, int depth, double soilShare, bool storageShort) =>
        width < FarmSide || depth < FarmSide || soilShare < SoilNeeded || storageShort ? PitUse.Store : PitUse.Farm;

    /// <summary>How far the fence stands out from a pit: one clear block inside it to walk on (decision 463).</summary>
    public const int FenceOut = 2;

    /// <summary>The ground level round a pit: the middle one of the heights just outside it, so one odd column does not set it.</summary>
    public static int Rim(IEnumerable<int> around)
    {
        var sorted = around.OrderBy(h => h).ToList();
        return sorted[sorted.Count / 2];
    }

    /// <summary>
    /// The fence round a pit, with one gate in the middle of the side nearest <paramref name="towardX"/>, <paramref name="towardZ"/>.
    /// The shape is the game's: the sides each post joins (in the order n, e, s, w), or for the gate the way it lies (n or w).
    /// </summary>
    public static List<(int x, int z, string shape, bool gate)> Fence(int minX, int minZ, int maxX, int maxZ, int towardX, int towardZ, int outBy = FenceOut)
    {
        int x0 = minX - outBy, x1 = maxX + outBy, z0 = minZ - outBy, z1 = maxZ + outBy;
        double dx = towardX - (minX + maxX) / 2.0, dz = towardZ - (minZ + maxZ) / 2.0;
        var gate = System.Math.Abs(dx) >= System.Math.Abs(dz)
            ? (x: dx > 0 ? x1 : x0, z: (minZ + maxZ) / 2, shape: "w")
            : (x: (minX + maxX) / 2, z: dz > 0 ? z1 : z0, shape: "n");
        bool On(int x, int z) => x >= x0 && x <= x1 && z >= z0 && z <= z1 && (x == x0 || x == x1 || z == z0 || z == z1);
        var posts = new List<(int, int, string, bool)> { (gate.x, gate.z, gate.shape, true) };
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                if (On(x, z) && (x, z) != (gate.x, gate.z))
                    posts.Add((x, z, (On(x, z - 1) ? "n" : "") + (On(x + 1, z) ? "e" : "") + (On(x, z + 1) ? "s" : "") + (On(x - 1, z) ? "w" : ""), false));
        return posts;
    }

    /// <summary>Days an old pit stands unused before it is lidded.</summary>
    public const double IdleDays = 2;

    /// <summary>A pit in use, or wanted, is open; one that has been neither for a while is lidded with dirt (decision 510).</summary>
    public static void Idle(Data.PitStoreData pit, bool used, bool needed, double today)
    {
        if (used || needed) { pit.Capped = false; pit.IdleSince = 0; return; }
        if (pit.IdleSince <= 0) pit.IdleSince = today;
        else if (today - pit.IdleSince >= IdleDays) pit.Capped = true;
    }

    /// <summary>The cover goes on from the edge inward, so each piece is laid from the rim or from cover already down.</summary>
    public static IEnumerable<(int x, int z)> CoverOrder(int minX, int minZ, int maxX, int maxZ) =>
        from x in Enumerable.Range(minX, maxX - minX + 1)
        from z in Enumerable.Range(minZ, maxZ - minZ + 1)
        orderby System.Math.Min(System.Math.Min(x - minX, maxX - x), System.Math.Min(z - minZ, maxZ - z)), z, x
        select (x, z);
}
