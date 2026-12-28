namespace VintageTowns.Core.Layout;

/// <summary>
/// The order the square's stone goes down (decision 441): small clumps scattered over the whole square with ragged edges, so a
/// half-finished square looks worn and patchy and not like one blob growing from the middle. Worked out from the column alone, so it is
/// the same after a restart.
/// </summary>
public static class Patches
{
    private const int Clump = 3;

    /// <summary>Lower goes down sooner: mostly where the clump falls, with enough of the column's own luck to fray it.</summary>
    public static double Order(int x, int z) =>
        Roll(Floor(x + (int)(Roll(x, z, 2) * 2), Clump), Floor(z + (int)(Roll(x, z, 3) * 2), Clump), 1) + 0.35 * Roll(x, z, 4);

    private static int Floor(int value, int size) => value >= 0 ? value / size : (value - size + 1) / size;

    private static double Roll(int x, int z, int salt)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)z * 668265263u + (uint)salt * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h ^ (h >> 16)) / (double)uint.MaxValue;
        }
    }
}
