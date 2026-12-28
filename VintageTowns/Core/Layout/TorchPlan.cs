using System.Collections.Generic;
using VintageTowns.Core.Building;

namespace VintageTowns.Core.Layout;

/// <summary>Where a town stands its torches outdoors (decision 446): round the square, along the road verges and beside each door.</summary>
public static class TorchPlan
{
    /// <summary>Blocks between torches along the road.</summary>
    public const int Spacing = 8;

    public static IEnumerable<(int x, int z)> Streets(TownLayout layout)
    {
        var sq = layout.Square;
        foreach (int x in new[] { sq.X, sq.MidX, sq.MaxX })
            foreach (int z in new[] { sq.Z, sq.MidZ, sq.MaxZ })
                if (x != sq.MidX || z != sq.MidZ) yield return (x, z);      // the middle is left for the well and fire

        foreach (var arm in layout.RoadArms)
        {
            bool along = arm.Width >= arm.Depth;
            int from = along ? arm.X : arm.Z, to = along ? arm.MaxX : arm.MaxZ;
            int low = (along ? arm.Z : arm.X) + 1, high = (along ? arm.MaxZ : arm.MaxX) - 1;   // on the verges, clear of the paving
            int n = 0;
            for (int a = from + Spacing / 2; a <= to; a += Spacing, n++)
            {
                int across = n % 2 == 0 ? low : high;
                yield return along ? (a, across) : (across, a);
            }
        }
    }

    /// <summary>Beside a door, not in front of it: one out from the wall and one to the side.</summary>
    public static (int x, int z) ByDoor(Rect area, (int x, int z, Facing outward) door)
    {
        var (ox, oz) = WallPlan.Outward(area, door.x, door.z);
        return (door.x + ox + (oz != 0 ? 1 : 0), door.z + oz + (ox != 0 ? 1 : 0));
    }
}
