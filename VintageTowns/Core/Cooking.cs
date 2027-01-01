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

    public const int GrainPerServing = 2, PotServings = 6, FewestServings = 2, PotsWanted = 3, StarterPots = 2;

    /// <summary>What one piece of firewood burns for, and how long a pot takes to come to the boil.</summary>
    public const int FirewoodSeconds = 24, HeatingSeconds = 40;

    /// <summary>Firewood enough to see a pot through (decision 660): a big pot burns far longer than a small one.</summary>
    public static int WoodFor(double cookingSeconds) => (int)Math.Ceiling((cookingSeconds + HeatingSeconds) / FirewoodSeconds);

    /// <summary>The game cooks a pot for ten seconds an item, and never under forty.</summary>
    private static Ingredient Wood(IEnumerable<Ingredient> food) =>
        Ingredient.Of(WoodFor(Math.Max(40, food.Where(i => i.Patterns[0] != Jug).Sum(i => i.Quantity) * 10)), "game:firewood");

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

        var inputs = new List<Ingredient> { Ingredient.Of(1, "game:claypot-*-fired") };
        if (twoKinds >= servings) { inputs.Add(Ingredient.Of(servings, kinds[0].Key)); inputs.Add(Ingredient.Of(servings, kinds[1].Key)); }
        else inputs.Add(Ingredient.Of(servings * GrainPerServing, kinds[0].Key));
        // With comb enough, honey goes over every serving: squeezed into the pot, leaving its wax (decision 614). The pot has
        // four places, so it takes one of the vegetable's or fruit's
        if (comb >= servings) inputs.Add(Ingredient.Of(servings, Comb));
        foreach (var extra in new[] { vegetables, fruit })
            if (extra.Where(e => e.Value >= servings).OrderByDescending(e => liked?.Invoke(e.Key) ?? 0).ThenByDescending(e => e.Value).ThenBy(e => e.Key, StringComparer.Ordinal).FirstOrDefault() is { Key: { } code })
                inputs.Add(Ingredient.Of(servings, code));
        inputs.Insert(1, Wood(inputs.Skip(1)));
        return new Recipe("porridge", $"pot of porridge ({servings} servings)", "item:game:firewood", 1, inputs.ToArray(), Servings: servings);
    }

    /// <summary>What the game takes in a stew or a soup, of what is grown or gathered (decision 653).</summary>
    public static bool InStew(string code) => code.StartsWith("game:mushroom-") || code.StartsWith("game:vegetable-") && code.Substring("game:vegetable-".Length)
        is "cabbage" or "carrot" or "onion" or "parsnip" or "turnip" or "pumpkin" or "cassava" or "bellpepper" or "olive" or "fennel";

    public static bool IsRawMeat(string code) => code is "game:redmeat-raw" or "game:poultry-raw" or "game:fish-raw";

    public const string Jug = "game:jug-*-fired";

    private static List<KeyValuePair<string, int>> Most(IReadOnlyDictionary<string, int> of, Func<string, int>? liked) =>
        of.OrderByDescending(e => liked?.Invoke(e.Key) ?? 0).ThenByDescending(e => e.Value).ThenBy(e => e.Key, StringComparer.Ordinal).ToList();

    private static int Wanted(double mealsStored, int people, int most) => Math.Min(Math.Min(PotServings, most), people - (int)Math.Ceiling(mealsStored));

    private static Recipe Pot(string id, string name, int servings, IEnumerable<Ingredient> food) => new(id, $"pot of {name} ({servings} servings)", "item:game:firewood", 1,
        new[] { Ingredient.Of(1, "game:claypot-*-fired"), Wood(food) }.Concat(food).ToArray(), Servings: servings);

    /// <summary>A stew of two lots to a serving: of two kinds where there is enough of each, else both of one.</summary>
    private static Recipe? Stew(string id, string name, IReadOnlyDictionary<string, int> main, double mealsStored, int people, IReadOnlyDictionary<string, int>? extra, Func<string, int>? liked)
    {
        var kinds = main.OrderByDescending(g => g.Value).ThenBy(g => g.Key, StringComparer.Ordinal).Take(2).ToList();
        if (kinds.Count == 0) return null;
        int second = kinds.Count > 1 ? kinds[1].Value : 0;
        int servings = Wanted(mealsStored, people, Math.Max(kinds[0].Value / 2, second));
        if (servings < FewestServings) return null;
        var food = second >= servings ? new List<Ingredient> { Ingredient.Of(servings, kinds[0].Key), Ingredient.Of(servings, kinds[1].Key) }
            : new List<Ingredient> { Ingredient.Of(servings * 2, kinds[0].Key) };
        if (extra != null && Most(extra, liked).FirstOrDefault(e => e.Value >= servings) is { Key: { } also }) food.Add(Ingredient.Of(servings, also));
        return Pot(id, name, servings, food);
    }

    /// <summary>Soup: water and one vegetable to a serving, and a second vegetable when there is enough of one.</summary>
    private static Recipe? Soup(IReadOnlyDictionary<string, int> vegetables, double mealsStored, int people, Func<string, int>? liked)
    {
        var kinds = Most(vegetables, liked);
        int servings = Wanted(mealsStored, people, vegetables.Values.DefaultIfEmpty(0).Max());
        if (servings < FewestServings) return null;
        var first = kinds.First(k => k.Value >= servings).Key;
        var food = new List<Ingredient> { Ingredient.Of(1, Jug), Ingredient.Of(servings, first) };
        if (kinds.FirstOrDefault(k => k.Key != first && k.Value >= servings) is { Key: { } also }) food.Add(Ingredient.Of(servings, also));
        return Pot("soup", "soup", servings, food);
    }

    /// <summary>
    /// The pot worth cooking for today (decision 653), or null: meat stew while there is raw meat, as that spoils first; else
    /// porridge, vegetable stew and soup by turns, of those that can be made. The vegetables and meat are ones the game takes.
    /// </summary>
    public static Recipe? Meal(IReadOnlyDictionary<string, int> grain, IReadOnlyDictionary<string, int> vegetables, IReadOnlyDictionary<string, int> fruit,
        IReadOnlyDictionary<string, int> meat, double mealsStored, int people, int comb, bool water, int day, Func<string, int>? liked = null)
    {
        var stewing = vegetables.Where(v => InStew(v.Key)).ToDictionary(v => v.Key, v => v.Value);
        if (Stew("meatystew", "meat stew", meat, mealsStored, people, stewing, liked) is { } meaty) return meaty;
        var can = new[]
        {
            Porridge(grain, vegetables, fruit, mealsStored, people, comb, liked),
            Stew("vegetablestew", "vegetable stew", stewing, mealsStored, people, null, liked),
            water ? Soup(stewing, mealsStored, people, liked) : null,
        }.OfType<Recipe>().ToList();
        return can.Count == 0 ? null : can[Math.Abs(day) % can.Count];
    }

    /// <summary>Jam, to be put up: two of one fruit and two combs of honey to a serving.</summary>
    public static Recipe? Jam(IReadOnlyDictionary<string, int> fruit, int comb)
    {
        var most = fruit.OrderByDescending(f => f.Value).ThenBy(f => f.Key, StringComparer.Ordinal).FirstOrDefault();
        int servings = Math.Min(PotServings, Math.Min(most.Value, comb) / 2);
        return servings < FewestServings ? null : Pot("jam", "jam", servings, new[] { Ingredient.Of(servings * 2, Comb), Ingredient.Of(servings * 2, most.Key) });
    }

    public const int PieDough = 4, PieFilling = 8;

    /// <summary>What goes in the next pie (decision 654): eight of one fruit, or failing that of one raw meat; null for none.</summary>
    public static string? PieFill(IReadOnlyDictionary<string, int> fruit, IReadOnlyDictionary<string, int> meat) =>
        new[] { fruit, meat }.Select(of => of.Where(e => e.Value >= PieFilling).OrderByDescending(e => e.Value).ThenBy(e => e.Key, StringComparer.Ordinal).Select(e => e.Key).FirstOrDefault())
            .FirstOrDefault(k => k != null);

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
        if (porridge.Servings > 0) return porridge.Servings;
        int first = porridge.Inputs[2].Quantity;
        // Two kinds of grain are a lot each; one kind is both lots at once
        return porridge.Inputs.Length > 3 && porridge.Inputs[3].Patterns[0].Contains("grain-") ? first : first / GrainPerServing;
    }

    /// <summary>Who cooks: the first of the town's cooks, and with none, its first farmer.</summary>
    public static NpcData? Cook(TownData town) =>
        town.Npcs.Where(n => n.Job == Jobs.Cook).OrderBy(n => n.Id, StringComparer.Ordinal).FirstOrDefault()
        ?? town.Npcs.Where(n => n.Job == Jobs.Farmer).OrderBy(n => n.Id, StringComparer.Ordinal).FirstOrDefault();
}
