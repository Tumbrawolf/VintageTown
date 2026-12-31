using System;

namespace VintageTowns.Core;

/// <summary>
/// Lanterns for the homes (decision 614): a candle of beeswax, then a copper lantern of a plate, nails and clear quartz.
/// The wax comes from the comb squeezed into a honeyed pot of porridge, and the quartz from the miners.
/// </summary>
public static class Lanterns
{
    public const int Quartz = 4, Wax = 3, Nails = 8, Plates = 1;
    public const string Made = "lantern-large-up";

    public static bool Wanted(int homesWithout, Func<string, int> count) => homesWithout > count(Made);

    /// <summary>The order to put in next, or null: a candle first, and the lantern once everything for it is in store.</summary>
    public static string? Next(int homesWithout, Func<string, int> count)
    {
        if (!Wanted(homesWithout, count)) return null;
        if (count("candle") == 0) return count("beeswax") >= Wax && count("flaxfibers") > 0 ? "candle" : null;
        return count("clearquartz") >= Quartz && count("metalplate-copper") >= Plates && count("metalnailsandstrips-copper") >= Nails
            ? "lantern-copper" : null;
    }
}
