using System;
using System.Linq;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Sleep;

/// <summary>Making what a job is short of from what the town holds, and that from what it holds, a few steps deep.</summary>
public static class SleepSupply
{
    private const int Deep = 3;

    public static int Held(Ledger ledger, string pattern) => ledger.Stock.Where(e => e.Value > 0 && Recipes.Match(pattern, e.Key)).Sum(e => e.Value);

    /// <summary>Whether there is enough of an ingredient, once whatever can be made of it has been.</summary>
    public static bool Have(Ledger ledger, Ingredient need, int depth = Deep)
    {
        while (ledger.Count(need) < need.Quantity)
        {
            if (depth <= 0) return false;
            // A coat goes on a person, it is not a way of getting leather or linen
            if (!Recipes.All.Any(r => !r.Id.StartsWith("coat-") && need.Matches(r.Code) && Craft(ledger, r, depth - 1))) return false;
        }
        return true;
    }

    /// <summary>One go at a recipe, its parts made first where they are lacking.</summary>
    public static bool Craft(Ledger ledger, Recipe recipe, int depth = Deep)
    {
        var way = Recipes.Way(recipe, ledger.Stock);
        foreach (var input in way.Inputs)
            if (!Have(ledger, input, depth)) return false;
        return SleepDay.Make(ledger, way);
    }

    public static bool Craft(Ledger ledger, string id) => Recipes.Find(id) is { } recipe && Craft(ledger, recipe);

    /// <summary>One of something held, by its code; null, with nothing taken, when there is none.</summary>
    public static string? TakeOne(Ledger ledger, Func<string, bool> which)
    {
        var code = ledger.Stock.Where(e => e.Value > 0 && which(e.Key)).OrderByDescending(e => e.Value).ThenBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => e.Key).FirstOrDefault();
        return code != null && ledger.Take(Ingredient.Of(1, code)) ? code : null;
    }
}
