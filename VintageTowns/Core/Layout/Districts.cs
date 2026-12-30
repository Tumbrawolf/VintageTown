using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Layout;

/// <summary>
/// Where everything that is not a house goes (decision 522): rows of equal yards behind the lots, square to the main road. Fields
/// on the longhouse's side; the potter's kiln yard and the dig pits on the other; woodland beyond. Pure rules.
/// </summary>
public static class Districts
{
    /// <summary>How far across from the middle of the road the first row starts: clear of the deepest lot.</summary>
    public const int Back = 28;
    public const int Pitch = 14, KilnSide = 10, ForestPitch = 28, ForestBack = 58;

    /// <summary>+1 or -1 across the road: the side the pits and kilns are on, away from the longhouse.</summary>
    public static int WorkSide(TownLayout l) => l.Civic is { } c && Across(l, c.MidX, c.MidZ) < Across(l, l.Square.MidX, l.Square.MidZ) ? 1 : -1;

    private static int Across(TownLayout l, int x, int z) => l.RoadAlongX ? z : x;

    /// <summary>Yards of this size in rows out from the road, each row nearest the square first.</summary>
    private static IEnumerable<Rect> Rows(TownLayout l, int side, int size, int back, int pitch, int rows, int reach)
    {
        int along = l.RoadAlongX ? l.Square.MidX : l.Square.MidZ, road = Across(l, l.Square.MidX, l.Square.MidZ);
        for (int row = 0; row < rows; row++)
        {
            int v = back + row * pitch, across = side > 0 ? road + v : road - v - (size - 1);
            for (int i = 0; i <= reach * 2; i++)
            {
                int k = i % 2 == 0 ? i / 2 : -(i + 1) / 2;   // 0, -1, 1, -2, 2 ...
                int u = along - size / 2 + k * pitch;
                yield return l.RoadAlongX ? new Rect(u, across, size, size) : new Rect(across, u, size, size);
            }
        }
    }

    /// <summary>Clear of every street and lot (and the longhouse).</summary>
    private static bool Open(TownLayout l, Rect r) =>
        !l.RoadArms.Any(a => a.Overlaps(r, 2)) && !l.Lots.Any(x => x.Area.Overlaps(r, 2)) && !(l.Civic is { } c && c.Overlaps(r, 2));

    public static Rect KilnYard(TownLayout l)
    {
        var rows = Rows(l, WorkSide(l), KilnSide, Back, Pitch, 4, 5).ToList();
        return rows.Where(r => Open(l, r)).DefaultIfEmpty(rows[0]).First();
    }

    public static IReadOnlyList<Rect> Fields(TownLayout l) => Rows(l, -WorkSide(l), AreaPlanner.FarmSide, Back, Pitch, 4, 5).Where(r => Open(l, r)).ToList();

    public static IReadOnlyList<Rect> Pits(TownLayout l)
    {
        var yard = KilnYard(l);
        return Rows(l, WorkSide(l), AreaPlanner.DigSide, Back, Pitch, 4, 5).Where(r => Open(l, r) && !r.Overlaps(yard, 3)).ToList();
    }

    public static IReadOnlyList<Rect> Woods(TownLayout l) =>
        Rows(l, WorkSide(l), AreaPlanner.ForestSide, ForestBack, ForestPitch, 1, 2)
            .Concat(Rows(l, -WorkSide(l), AreaPlanner.ForestSide, ForestBack, ForestPitch, 1, 2)).Where(r => Open(l, r)).ToList();

    public static Dictionary<string, IReadOnlyList<Rect>> For(TownLayout l) => new()
    {
        [WorkAreas.Farm] = Fields(l), [WorkAreas.Digging] = Pits(l), [WorkAreas.Forestry] = Woods(l),
    };
}
