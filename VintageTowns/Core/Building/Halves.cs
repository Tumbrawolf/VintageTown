using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>
/// The two halves of a building, one for each of two builders (decision 416). A half is a long side and the end next to it, so the two
/// work apart; the floor, the roof and the beds divide down the middle.
/// </summary>
public static class Halves
{
    public const int Builders = 2;
    /// <summary>The smallest town that puts a second person on the building.</summary>
    public const int PeopleForTwo = 6;

    /// <summary>Which half a column belongs to: 0 or 1.</summary>
    public static int Of(Rect r, Facing faces, int x, int z)
    {
        if (faces is Facing.North or Facing.South)
        {
            if (z == r.Z) return 0;
            if (z == r.MaxZ) return 1;
            if (x == r.MaxX) return 0;
            if (x == r.X) return 1;
            return z <= r.MidZ ? 0 : 1;
        }
        if (x == r.X) return 0;
        if (x == r.MaxX) return 1;
        if (z == r.Z) return 0;
        if (z == r.MaxZ) return 1;
        return x <= r.MidX ? 0 : 1;
    }
}
