using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>The town's cooking (decision 556): porridge in a clay pot over a fire. Pure rules.</summary>
public static class Cooking
{
    /// <summary>
    /// Food held back from eating because it can still be cooked into something better. It grows with what the cook knows: the game
    /// has stews, soups, pies and jams too, and as the town learns them their makings belong here.
    /// </summary>
    public static bool KeptForCooking(string path) =>
        path.StartsWith("grain-") || path.StartsWith("flour-") || path.StartsWith("dough-") || path.EndsWith("-raw") || path is "fat" or "fat-rendered";

    /// <summary>Rendered fat kept for lamps and for sealing crocks, and the grain in store before porridge is put up in them (decision 595).</summary>
    public const int RenderedKept = 8, CrockServings = 4, GrainToPreserve = 40;
    /// <summary>With less rendered than this, and food in store, fat is seen to before the day's porridge.</summary>
    public const int RenderedShort = 2;
    public const double FedEnoughToRender = 3;

    /// <summary>Fat to render at the fire, up to four pieces; null when there is none or enough is rendered.</summary>
    public static Recipe? Render(int fat, int rendered)
    {
        if (fat < 1 || rendered >= RenderedKept) return null;
        return new Recipe("render", "lot of fat to render", "item:game:firewood", 1,
            new[] { Ingredient.Of(1, "game:firewood"), Ingredient.Of(Math.Min(4, fat), "game:fat") });
    }

    /// <summary>With less than this left before it spoils, nothing is held back: it is eaten.</summary>
    public const double EatAnywayHours = 24;

    public const int GrainPerServing = 2, PotServings = 6, FewestServings = 2, Firewood = 4, PotsWanted = 3, StarterPots = 2;

    /// <summary>
    /// The pot of porridge worth cooking now, as what has to be fetched for it, or null. Porridge takes two lots of grain, and a
    /// vegetable and a fruit when there are enough of one kind. No more than a serving a head is kept, as it goes off in days.
    /// </summary>
    public const string Comb = "game:honeycomb";

    public static Recipe? Porridge(IReadOnlyDictionary<string, int> grain, IReadOnlyDictionary<string, int> vegetables,
        IReadOnlyDictionary<string, int> fruit, double mealsStored, int people, int comb = 0, Func<string, int>? liked = null)
    {
        var kinds = grain.OrderByDescending(g => g.Value).ThenBy(g => g.Key, StringComparer.Ordinal).Take(2).ToList();
        if (kinds.Count == 0) return null;
        int oneKind = kinds[0].Value / GrainPerServing, twoKinds = kinds.Count > 1 ? kinds[1].Value : 0;
        int servings = Math.Min(Math.Min(PotServings, Math.Max(oneKind, twoKinds)), people - (int)Math.Ceiling(mealsStored));
        if (servings < FewestServings) return null;

        var inputs = new List<Ingredient> { Ingredient.Of(1, "game:claypot-*-fired"), Ingredient.Of(Firewood, "game:firewood") };
        if (twoKinds >= servings) { inputs.Add(Ingredient.Of(servings, kinds[0].Key)); inputs.Add(Ingredient.Of(servings, kinds[1].Key)); }
        else inputs.Add(Ingredient.Of(servings * GrainPerServing, kinds[0].Key));
        // With comb enough, honey goes over every serving: squeezed into the pot, leaving its wax (decision 614). The pot has
        // four places, so it takes one of the vegetable's or fruit's
        if (comb >= servings) inputs.Add(Ingredient.Of(servings, Comb));
        foreach (var extra in new[] { vegetables, fruit })
            if (extra.Where(e => e.Value >= servings).OrderByDescending(e => liked?.Invoke(e.Key) ?? 0).ThenByDescending(e => e.Value).ThenBy(e => e.Key, StringComparer.Ordinal).FirstOrDefault() is { Key: { } code })
                inputs.Add(Ingredient.Of(servings, code));
        return new Recipe("porridge", $"pot of porridge ({servings} servings)", "item:game:firewood", 1, inputs.ToArray());
    }

    public const int Loaves = 4, OvenFirewood = 6, OvenClay = 70;

    public enum BreadStep { None, Grind, Knead, Bake }

    /// <summary>
    /// The next thing to do towards bread (decision 558), and for how many loaves: bake what dough there is, knead what flour
    /// there is, or grind grain. Nothing is ground or kneaded once there is a loaf a head in store.
    /// </summary>
    public static (BreadStep step, int loaves) Bread(int grain, int flour, int dough, int stored, int people)
    {
        if (dough > 0) return (BreadStep.Bake, Math.Min(Loaves, dough));   // dough does not keep
        int want = Math.Min(Loaves, people - stored);
        if (want < 1) return (BreadStep.None, 0);
        if (flour > 0) return (BreadStep.Knead, Math.Min(want, flour));
        return grain >= want && want >= FewestServings ? (BreadStep.Grind, want) : (BreadStep.None, 0);
    }

    /// <summary>Servings a porridge from <see cref="Porridge"/> is for: what each of its grain lots comes in.</summary>
    public static int ServingsOf(Recipe porridge)
    {
        int first = porridge.Inputs[2].Quantity;
        // Two kinds of grain are a lot each; one kind is both lots at once
        return porridge.Inputs.Length > 3 && porridge.Inputs[3].Patterns[0].Contains("grain-") ? first : first / GrainPerServing;
    }

    /// <summary>Who cooks: the first of the town's cooks, and with none, its first farmer.</summary>
    public static NpcData? Cook(TownData town) =>
        town.Npcs.Where(n => n.Job == Jobs.Cook).OrderBy(n => n.Id, StringComparer.Ordinal).FirstOrDefault()
        ?? town.Npcs.Where(n => n.Job == Jobs.Farmer).OrderBy(n => n.Id, StringComparer.Ordinal).FirstOrDefault();
}
