using System.Collections.Generic;
using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>One column of scaffolding: just outside a long wall, how high it stands above the floor, and its place along the wall.</summary>
public record ScaffoldColumn(int X, int Z, int Height, int Along);

/// <summary>
/// Scaffolding for the roof (decision 455): along both long walls, two steps up and then a walkway level with the wall tops, from
/// which the builder reaches the ridge. Pure rules.
/// </summary>
public static class ScaffoldPlan
{
    public const int Walkway = WallPlan.Height, SticksPerBlock = 2;

    public static IEnumerable<ScaffoldColumn> Columns(Rect r, Facing faces)
    {
        bool alongX = faces is Facing.North or Facing.South;
        int length = alongX ? r.Width : r.Depth;
        for (int a = 0; a < length; a++)
        {
            int height = System.Math.Min(a + 1, Walkway);
            yield return alongX ? new ScaffoldColumn(r.X + a, r.Z - 1, height, a) : new ScaffoldColumn(r.X - 1, r.Z + a, height, a);
            yield return alongX ? new ScaffoldColumn(r.X + a, r.MaxZ + 1, height, a) : new ScaffoldColumn(r.MaxX + 1, r.Z + a, height, a);
        }
    }
}
