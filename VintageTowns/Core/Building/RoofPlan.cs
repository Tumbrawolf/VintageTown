using System.Collections.Generic;
using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>One roof block: its column, height above the floor, whether it is the ridge, and for a slope the side that stands higher.</summary>
public record RoofCell(int X, int Up, int Z, bool Ridge, Facing High);

/// <summary>One bed: the head's column, the way from the head to the foot, and where the builder stands to make it up.</summary>
public record BedSpot(int X, int Z, Facing Foot, int StandX, int StandZ);

/// <summary>
/// The longhouse's thatch roof and beds (decision 415). The roof runs the long way, a slope from each long wall up to a ridge; the
/// triangles left at both ends are filled with wall (<see cref="WallPlan"/>). Beds stand head to the long walls, leaving the middle
/// clear to walk between the doors. Pure rules.
/// </summary>
public static class RoofPlan
{
    public const int Slopes = 78, Ridges = 13, Beds = 8;
    private static readonly int[] BedsAlong = { 2, 4, 8, 10 };

    private static bool AlongX(Facing faces) => faces is Facing.North or Facing.South;

    /// <summary>Every roof block, lowest first. The long walls carry the first row; the ridge goes on last.</summary>
    public static IEnumerable<RoofCell> Roof(Rect r, Facing faces)
    {
        bool alongX = AlongX(faces);
        int across = alongX ? r.Depth : r.Width, along = alongX ? r.Width : r.Depth;
        RoofCell At(int a, int c, int up, bool ridge, Facing high) =>
            alongX ? new RoofCell(r.X + a, up, r.Z + c, ridge, high) : new RoofCell(r.X + c, up, r.Z + a, ridge, high);

        for (int step = 0; step < across / 2; step++)
            for (int a = 0; a < along; a++)
            {
                yield return At(a, step, WallPlan.Height + 1 + step, false, alongX ? Facing.South : Facing.East);
                yield return At(a, across - 1 - step, WallPlan.Height + 1 + step, false, alongX ? Facing.North : Facing.West);
            }
        for (int a = 0; a < along; a++)
            yield return At(a, across / 2, WallPlan.Height + 1 + across / 2, true, faces);
    }

    /// <summary>The column just outside the nearer long wall, to work on a roof block from.</summary>
    public static (int x, int z) StandOutside(Rect r, Facing faces, int x, int z) =>
        AlongX(faces) ? (x, z <= r.MidZ ? r.Z - 1 : r.MaxZ + 1) : (x <= r.MidX ? r.X - 1 : r.MaxX + 1, z);

    public static IEnumerable<BedSpot> BedsIn(Rect r, Facing faces)
    {
        foreach (int a in BedsAlong)
        {
            if (AlongX(faces))
            {
                yield return new BedSpot(r.X + a, r.Z + 1, Facing.South, r.X + a, r.MidZ);
                yield return new BedSpot(r.X + a, r.MaxZ - 1, Facing.North, r.X + a, r.MidZ);
            }
            else
            {
                yield return new BedSpot(r.X + 1, r.Z + a, Facing.East, r.MidX, r.Z + a);
                yield return new BedSpot(r.MaxX - 1, r.Z + a, Facing.West, r.MidX, r.Z + a);
            }
        }
    }
}
