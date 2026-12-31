using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// The metal armour of those who go out (decision 597). Townspeople cannot show the game's armour, so what they have put on is
/// kept with them and takes the edge off what hurts them. Pure rules.
/// </summary>
public static class Armour
{
    public static readonly string[] Parts = { "head", "body", "legs" };
    // Worst first
    private static readonly string[] Kinds = { "lamellar", "chain", "scale", "plate" };

    public static bool Wears(string job) => job is Jobs.Hunter or Jobs.Scout or Jobs.Prospector or Jobs.Guard;

    /// <summary>The part and worth of a piece by its code path, "armor-head-plate-copper"; null when it is not town armour.</summary>
    public static (string part, int rank)? Of(string path)
    {
        var bits = path.Split('-');
        return bits.Length == 4 && bits[0] == "armor" && Array.IndexOf(Parts, bits[1]) >= 0 && Array.IndexOf(Kinds, bits[2]) is var rank and >= 0 && bits[3] == "copper"
            ? (bits[1], rank) : null;
    }

    /// <summary>What is left of a hurt with these pieces on.</summary>
    public static float Factor(IEnumerable<string> worn) => 1f - worn.Select(Of).Where(p => p != null).Sum(p =>
        (p!.Value.part == "body" ? 0.25f : 0.1f) * (p.Value.rank >= 2 ? 1.3f : 1f));
}
