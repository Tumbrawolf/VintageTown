using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>
/// What each townsperson likes to eat (decision 625): a few particular ingredients. Each one in a food fills them a little more,
/// and they add up when a dish holds several. Pure rules.
/// </summary>
public static class Tastes
{
    public const int Each = 3;
    public const double Extra = 0.15;

    private static readonly string[] Pool =
    {
        "spelt", "rye", "turnip", "parsnip", "carrot", "onion", "cabbage", "cranberry", "redcurrant", "blackcurrant", "blueberry", "mushroom",
        "redmeat", "bushmeat", "honey",
    };

    /// <summary>One person's favourites, the same every time for the same person.</summary>
    public static IReadOnlyList<string> Of(string person)
    {
        uint seed = 2166136261;   // not GetHashCode, which changes from run to run
        foreach (char c in person) seed = unchecked((seed ^ c) * 16777619);
        var left = Pool.ToList();
        var liked = new List<string>();
        for (int i = 0; i < Each; i++)
        {
            seed = unchecked(seed * 1103515245 + 12345);
            int at = (int)((seed >> 16) % (uint)left.Count);
            liked.Add(left[at]);
            left.RemoveAt(at);
        }
        return liked;
    }

    /// <summary>The ingredient a thing is made of, by its code path; "" for what is no ingredient.</summary>
    public static string Ingredient(string path)
    {
        var parts = path.Split('-');
        return parts[0] switch
        {
            "grain" or "flour" or "dough" or "bread" or "vegetable" or "pickledvegetable" or "fruit" when parts.Length > 1 => parts[1],
            "mushroom" or "redmeat" or "bushmeat" or "poultry" => parts[0],
            "honeycomb" => "honey",
            _ => "",
        };
    }

    /// <summary>How much more a food of these things fills someone who likes <paramref name="liked"/>.</summary>
    public static double Bonus(IReadOnlyList<string> liked, IEnumerable<string> paths) =>
        1 + Extra * paths.Select(Ingredient).Distinct().Count(liked.Contains);
}
