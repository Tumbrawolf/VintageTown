using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>
/// The great cellar (decision 627): a room under the square, below every other cellar, reached from inside the longhouse by stairs two
/// wide, then a passage with doors. <c>level</c> is the longhouse floor. Pure rules.
/// </summary>
public static class GreatCellar
{
    /// <summary>The room is this wide and long inside and this high; its floor is this far below the longhouse floor.</summary>
    public const int Side = 9, High = 3, Down = 7;

    /// <summary>The longhouse rows (along it) the stairs take, clear of the beds and of the way in at the doors.</summary>
    private static readonly int[] Rows = { 6, 7 };

    public record Plan(IReadOnlyList<(int x, int y, int z)> Dig, IReadOnlyList<(int x, int y, int z, Facing outward)> Doors,
        IReadOnlyList<(int x, int y, int z)> Spots, IReadOnlyList<(int x, int z)> Stairwell, (int x, int z) Stand, int ToFirstDoors);

    /// <summary>Null when the square does not lie out in front of the longhouse, or is too small for the room.</summary>
    public static Plan? For(Rect house, Facing front, Rect square, int level)
    {
        bool alongX = front is Facing.North or Facing.South;
        // c counts from the front wall into the house, and below nought out from it; a counts along the house
        (int x, int z) At(int c, int a) => front switch
        {
            Facing.North => (house.X + a, house.Z + c),
            Facing.South => (house.X + a, house.MaxZ - c),
            Facing.West => (house.X + c, house.Z + a),
            _ => (house.MaxX - c, house.Z + a),
        };
        // The square in the house's own terms, to find room for a room under it
        (int c, int a) Local(int x, int z) => front switch
        {
            Facing.North => (z - house.Z, x - house.X),
            Facing.South => (house.MaxZ - z, x - house.X),
            Facing.West => (x - house.X, z - house.Z),
            _ => (house.MaxX - x, z - house.Z),
        };
        var one = Local(square.X, square.Z);
        var two = Local(square.MaxX, square.MaxZ);
        int near = Math.Min(-4, Math.Max(one.c, two.c)), far = Math.Min(one.c, two.c);
        int left = Math.Min(one.a, two.a), right = Math.Max(one.a, two.a);
        if (near < -40 || near - Side < far || right - left + 1 < Side) return null;
        int edge = near;
        // Centred on the stairs where the square allows; where it lies off to one side, the passage turns once to reach it
        int first = Math.Clamp(Rows[0] - (Side - 2) / 2, left, right - Side + 1);
        bool straight = first <= Rows[0] && Rows[1] <= first + Side - 1;
        int turn = edge - 4;

        var dig = new List<(int, int, int)>();
        var stairwell = new List<(int, int)>();
        void Cell(int c, int a, int y) { var p = At(c, a); dig.Add((p.x, y, p.z)); }
        // The stairs: each a block lower than the last; the first two open the floor
        for (int k = 0; k < Down - 1; k++)
            foreach (int a in Rows)
            {
                Cell(4 - k, a, level - k + 1);
                Cell(4 - k, a, level - k);
                if (k < 2) stairwell.Add(At(4 - k, a));
            }
        int floor = level - (Down - 1);   // the lowest air block: of the last stair, the passage and the room
        for (int c = 4 - (Down - 1); c > (straight ? edge : turn - 1); c--)
            foreach (int a in Rows) { Cell(c, a, floor + 1); Cell(c, a, floor); }
        if (!straight)
            for (int a = first > Rows[1] ? Rows[1] + 1 : first + Side; a <= (first > Rows[1] ? first - 1 : Rows[0] - 1); a++)
                foreach (int c in new[] { turn + 1, turn }) { Cell(c, a, floor + 1); Cell(c, a, floor); }
        for (int c = edge; c > edge - Side; c--)
            for (int a = first; a < first + Side; a++)
                for (int y = floor + High - 1; y >= floor; y--) Cell(c, a, y);

        var outward = front;
        var doors = new List<(int, int, int, Facing)>();
        // A door at the foot of the stairs, and another at the room where the passage between is long enough to shut off
        int foot = 4 - (Down - 1);
        foreach (int c in straight && foot - (edge + 1) >= 2 ? new[] { foot, edge + 1 } : new[] { foot })
            foreach (int a in Rows) { var p = At(c, a); doors.Add((p.x, floor, p.z, outward)); }

        var spots = new List<(int, int, int)>();
        for (int c = edge; c > edge - Side; c--)
            for (int a = first; a < first + Side; a++)
            {
                bool wall = c == edge - Side + 1 || a == first || a == first + Side - 1;
                // Nothing set against the side the turned passage comes in by
                bool way = !straight && a == (first > Rows[0] ? first : first + Side - 1) && (c == turn || c == turn + 1);
                if (wall && !way && (c + a) % 2 == 0) { var p = At(c, a); spots.Add((p.x, floor, p.z)); }
            }
        // The stairs and the doorway at their foot: dug and shut off before the rest is opened, so the longhouse stays a closed room
        return new Plan(dig.Distinct().ToList(), doors, spots, stairwell, At(5, Rows[0]), (Down - 1) * Rows.Length * 2 + Rows.Length * 2);
    }
}
