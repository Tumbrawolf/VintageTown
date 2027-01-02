using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Sleep;

/// <summary>What a sleeping town is asked to have made: so many goes at one recipe.</summary>
[ProtoContract]
public sealed class SleepOrder
{
    [ProtoMember(1)] public string Recipe = "";
    [ProtoMember(2)] public int Left;
}

/// <summary>What a day needs to know of a sleeping town.</summary>
public sealed class SleepTown
{
    public int Mouths;
    /// <summary>Children among them, who eat half a share.</summary>
    public int Young;
    /// <summary>Goes at a recipe the town's crafters get through in a day.</summary>
    public int CraftsADay = 12;
    public List<SleepOrder> Orders = new();
    /// <summary>Days one person can live on one of a thing; nothing for what is not eaten.</summary>
    public Func<string, double> FoodDays = _ => 0;

    public int Farmers, Woodcutters;
    /// <summary>Gatherers, hunters, and those who leave their own work to gather when food is short.</summary>
    public int Gatherers, Hunters, Helpers;
    /// <summary>Hunters feed themselves out in the country (decision 572), so they are not counted at the table.</summary>
    public int Eaters => Math.Max(0, Mouths - Hunters);
    public List<SleepSpot> Spots = new();
    public int Traps, Seed;
    public int Diggers, Miners;
    public List<SleepDig> Digs = new(), Mines = new();
    public int Builders;
    public List<SleepPiece> Pieces = new();
    /// <summary>What is left of the cellars.</summary>
    public List<SleepPiece> Cellar = new();
    public List<SleepPiece> Roads = new();
    /// <summary>Road cells done in the day just lived.</summary>
    public int Paved;
    public int Potters, Smiths, Tailors;
    public bool Beekeeper;
    public int Kilns;
    /// <summary>What each raw clay piece comes out of a kiln as.</summary>
    public Dictionary<string, string> Fired = new();
    /// <summary>Fired or firing in the kilns already, so it is not made twice.</summary>
    public Dictionary<string, int> InKiln = new();
    public bool Tiles, Bricks, Forge, AnvilDown, Lantern, Quern, Water;
    /// <summary>What the mould set out on the forge casts.</summary>
    public string Mould = "";
    /// <summary>Nuggets in one chunk of each ore held.</summary>
    public Dictionary<string, int> Chunks = new();
    /// <summary>How many of each kind of tool are wanted for the hands that use it.</summary>
    public Dictionary<string, int> Users = new();
    public List<SleepBarrel> Barrels = new();
    public List<string> Coatless = new();
    public Dictionary<string, string> Coats = new();
    public List<SleepHive> Hives = new();
    /// <summary>Whether cobblestone may be laid up without clay, as the server has it.</summary>
    public bool FreeMortar;
    /// <summary>What comes out of a trap that has caught something, and what can bait one.</summary>
    public Dictionary<string, int> TrapCatch = new();
    public List<string> Bait = new();
    public List<SleepPlot> Plots = new();
    public Dictionary<string, CropFacts> Crops = new();
    public SleepWoodland Woodland = new();
    /// <summary>The coldest it gets on a given day, and whether that day is in winter, from the game's climate for the town.</summary>
    public Func<int, float> NightLow = _ => 10;
    public Func<int, bool> Winter = _ => false;
    // How much one pair of hands gets through in a day, and how long a sapling takes: to be measured against awake towns
    /// <summary>Plots of food and of other crops the town wants standing.</summary>
    public int FoodWanted { get; set; } = int.MaxValue;
    public int OtherWanted { get; set; } = int.MaxValue;
    public float Slowness { get; set; } = 1;
    public bool Storehouse { get; set; }
    public int PlotsAFarmerADay = 20, TreesAWoodcutterADay = 2, TreeGrowDays = 60, SeedsPerTree = 2;
}

/// <summary>What came of a day.</summary>
public record SleepReport(int Cooked, int Crafted, double Hungry, int Harvested = 0, int Sown = 0, int Felled = 0, int Picked = 0, int Meat = 0, int Dug = 0, int Mined = 0, int Built = 0, int Potted = 0, int Smithed = 0, int Coats = 0, int Comb = 0, int Paved = 0);

/// <summary>
/// One day of a sleeping town, done step by step with the same recipes the awake town uses (decision 662): the pot is cooked,
/// trees are felled, the fields worked, the country gathered and hunted, the pits and mine dug, the site built on, the
/// potter, smith, tailor and beekeeper at their work, the pot cooked, people eat and the workshop orders are done.
/// </summary>
public static class SleepDay
{
    /// <summary>A serving of cooked food, whatever went in the pot.</summary>
    public const string Meal = "meal";

    public static SleepReport Run(Ledger ledger, SleepTown town, int day)
    {
        int felled = SleepForestry.Run(ledger, town);
        var (harvested, sown) = SleepFields.Run(ledger, town, day);
        int picked = SleepForage.Gather(ledger, town, day), meat = SleepForage.Hunt(ledger, town, day);
        var (dug, mined) = SleepDigging.Run(ledger, town, day);
        int built = SleepBuilding.Run(ledger, town);
        int potted = SleepTrades.Potter(ledger, town), smithed = SleepTrades.Smith(ledger, town), coats = SleepTrades.Tailor(ledger, town), comb = SleepTrades.Bees(ledger, town);
        int cooked = Cook(ledger, town, day);
        SleepForage.Roast(ledger, town);
        double hungry = Eat(ledger, town);
        return new SleepReport(cooked, Craft(ledger, town), hungry, harvested, sown, felled, picked, meat, dug, mined, built, potted, smithed, coats, comb, town.Paved);
    }

    private static Dictionary<string, int> Of(Ledger ledger, Func<string, bool> which) =>
        ledger.Stock.Where(e => e.Value > 0 && which(e.Key)).ToDictionary(e => e.Key, e => e.Value);

    private static int Cook(Ledger ledger, SleepTown town, int day)
    {
        int cooked = 0;
        for (int pot = 0; pot < Cooking.PotsWanted && ledger.Stock.GetValueOrDefault(Meal) < town.Mouths; pot++)
        {
            if (!ledger.Has("game:claypot-*-fired")) break;
            var recipe = Cooking.Meal(Of(ledger, k => k.StartsWith("game:grain-")), Of(ledger, k => k.StartsWith("game:vegetable-") || k.StartsWith("game:mushroom-")),
                Of(ledger, k => k.StartsWith("game:fruit-")), Of(ledger, Cooking.IsRawMeat), ledger.Stock.GetValueOrDefault(Meal), town.Mouths,
                ledger.Stock.GetValueOrDefault(Cooking.Comb), ledger.Has(Cooking.Jug), day + pot);
            if (recipe == null) break;
            // The pot and the jug are used, not used up
            var spent = recipe.Inputs.Where(i => !i.Patterns[0].Contains("claypot") && i.Patterns[0] != Cooking.Jug).ToList();
            foreach (var wood in spent.Where(i => i.Patterns[0] == "game:firewood")) Split(ledger, wood);
            if (spent.Any(i => ledger.Count(i) < i.Quantity)) break;
            foreach (var i in spent) ledger.Take(i);
            ledger.Add(Meal, Cooking.ServingsOf(recipe));
            cooked += Cooking.ServingsOf(recipe);
        }
        return cooked;
    }

    /// <summary>Logs split until there is firewood enough, if there is an axe to do it with.</summary>
    private static void Split(Ledger ledger, Ingredient wanted)
    {
        if (Recipes.Find("firewood") is not { } split) return;
        while (ledger.Count(wanted) < wanted.Quantity && Make(ledger, split)) { }
    }

    /// <summary>Everyone eats a day's food: cooked servings first, then what can be eaten as it is. Returns the share of mouths unfed.</summary>
    private static double Eat(Ledger ledger, SleepTown town)
    {
        double all = Math.Max(0, town.Eaters - town.Young * (1 - Births.FoodShare)), wanted = all;
        foreach (var code in ledger.Stock.Keys.Where(k => town.FoodDays(k) > 0).OrderBy(k => k != Meal).ThenBy(k => k, StringComparer.Ordinal).ToList())
        {
            double each = town.FoodDays(code);
            int n = Math.Min(ledger.Stock[code], (int)Math.Ceiling(wanted / each - 1e-9));
            if (n <= 0) continue;
            ledger.Take(Ingredient.Of(n, code));
            wanted -= n * each;
            if (wanted <= 1e-9) return 0;
        }
        return all <= 0 ? 0 : Math.Max(0, wanted) / all;
    }

    private static int Craft(Ledger ledger, SleepTown town)
    {
        int done = 0;
        foreach (var order in town.Orders)
            while (order.Left > 0 && done < town.CraftsADay && Recipes.Find(order.Recipe) is { } recipe && Make(ledger, Recipes.Way(recipe, ledger.Stock)))
            {
                order.Left--;
                done++;
            }
        town.Orders.RemoveAll(o => o.Left <= 0);
        return done;
    }

    /// <summary>One go at a recipe: its goods used and its product added. False, with nothing taken, if anything is lacking.</summary>
    public static bool Make(Ledger ledger, Recipe recipe)
    {
        if (recipe.Tool is { } tool && !ledger.Has("game:" + tool + "-*")) return false;
        if (Recipes.Missing(recipe, ledger.Stock).Count > 0) return false;
        foreach (var input in recipe.Inputs)
            if (!ledger.Take(input)) return false;
        ledger.Add(recipe.Code, recipe.Quantity);
        return true;
    }
}
