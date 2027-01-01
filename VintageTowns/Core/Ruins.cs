using System;

namespace VintageTowns.Core;

/// <summary>
/// What becomes of a town nobody is left in (decisions 680, 689, 691, 706, 707): it wears further each year it stands empty, and
/// one on good land is lived in again after a year or more.
/// </summary>
public static class Ruins
{
    public const double Roof = 0.4, Wall = 0.12, Door = 0.7, Overgrowth = 0.12, Trees = 0.03, Kept = 0.2, Returning = 0.2;
    public const int MostStages = 5, MostSettlers = 5;

    /// <summary>How worn it is: once when it falls, and once more for each year since.</summary>
    public static int Stage(int fallen, int today, int year) => fallen == 0 ? 0 : Math.Min(MostStages, 1 + Math.Max(0, today - fallen) / Math.Max(1, year));

    /// <summary>
    /// Whether the thing here has gone by this stage: the same answer every time for a place, and what has once gone stays gone.
    /// </summary>
    public static bool Gone(int x, int y, int z, int stage, double chance)
    {
        uint hash = unchecked((uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791));
        hash = unchecked((hash ^ (hash >> 13)) * 1274126177);
        double roll = (hash ^ (hash >> 16)) % 10000 / 10000.0;
        return roll < 1 - Math.Pow(1 - chance, stage);
    }

    /// <summary>One to three years after it fell.</summary>
    public static int ResettleDay(int fallen, int year, Random rng) => fallen + year + rng.Next(2 * year + 1);

    /// <summary>Land worth coming back to has two of water, soil and ore.</summary>
    public static bool GoodSite(bool water, bool soil, bool ore) => (water ? 1 : 0) + (soil ? 1 : 0) + (ore ? 1 : 0) >= 2;
}
