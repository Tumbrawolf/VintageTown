using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>Where a building's sign stands (decision 456): just outside the front door, one to the side so the way in stays clear.</summary>
public static class SignPlan
{
    public static (int x, int z, int outX, int outZ) Spot(Rect r, Facing faces)
    {
        var (x, z, outward) = WallPlan.DoorsOf(r, faces)[0];
        int outX = outward == Facing.East ? 1 : outward == Facing.West ? -1 : 0;
        int outZ = outward == Facing.South ? 1 : outward == Facing.North ? -1 : 0;
        return (x + outX + (outX == 0 ? 1 : 0), z + outZ + (outZ == 0 ? 1 : 0), outX, outZ);
    }

    public static string Title(Design d) => char.ToUpperInvariant(d.Name[0]) + d.Name.Substring(1);
}
