using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

public enum PitUse { Farm, Store }

/// <summary>What a used-up dig pit becomes (decision 449): a field in the bottom when it is big enough, else a roofed store.</summary>
public static class PitPlan
{
    public const int FarmSide = 7;
    public const double SoilNeeded = 0.6;

    public static PitUse Choose(int width, int depth, double soilShare, bool storageShort) =>
        width < FarmSide || depth < FarmSide || soilShare < SoilNeeded || storageShort ? PitUse.Store : PitUse.Farm;

    /// <summary>The cover goes on from the edge inward, so each piece is laid from the rim or from cover already down.</summary>
    public static IEnumerable<(int x, int z)> CoverOrder(int minX, int minZ, int maxX, int maxZ) =>
        from x in Enumerable.Range(minX, maxX - minX + 1)
        from z in Enumerable.Range(minZ, maxZ - minZ + 1)
        orderby System.Math.Min(System.Math.Min(x - minX, maxX - x), System.Math.Min(z - minZ, maxZ - z)), z, x
        select (x, z);
}
