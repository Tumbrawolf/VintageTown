using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core;

/// <summary>What keeps a town going with nobody to give it anything (decisions 525 to 528). Pure rules.</summary>
public static class Bootstrap
{
    /// <summary>Gathering with no area marked: how far from the middle of town.</summary>
    public const int Ring = 80;
    /// <summary>The most loose goods of one kind the ring is gathered for.</summary>
    public const int LooseWanted = 32;

    /// <summary>Empty chest slots only food may take (decision 560).</summary>
    public const int SlotsForFood = 2;

    /// <summary>
    /// The founding container is a storage vessel: a reed chest's 8 slots would not hold the pots, tools and seeds together, and
    /// what did not fit was lost without a word (decision 566).
    /// </summary>
    public const string FoundingContainer = "storagevessel-blue-fired";
    public const int FoundingSlots = 12;

    /// <summary>
    /// A new town is given this many vessels, the first holding its founding goods and the rest empty: with one, the stores were
    /// full within days and what was dug or gathered stayed in people's bags (decision 606).
    /// </summary>
    public const int FoundingVessels = 4;

    /// <summary>A new town's first chest holds one flint tool for each kind of work (decision 562).</summary>
    public static readonly string[] StarterTools = { "axe-flint", "hoe-flint", "shovel-flint", "knife-generic-flint", "spear-generic-flint" };

    /// <summary>Turnip seed a new town starts with: the quick crop that fills its first food plots.</summary>
    public const int StarterTurnipSeeds = 32;
    /// <summary>
    /// Food a new town arrives with (decision 574): cured meat and grain, which both keep for months. About a week for the
    /// founders, so building does not wait while the first food is gathered.
    /// </summary>
    public static readonly (string code, int count)[] StarterFood = { ("redmeat-cured", 64), ("grain-spelt", 64) };

    /// <summary>Below this many days of food in store, wild food is gathered before anything else.</summary>
    public const double LowFoodDays = 3;
    /// <summary>Wild crops are picked while the town holds fewer seeds of them than this, and trips made under the total.</summary>
    public const int SeedsWanted = 8, SeedTripUnder = 4;
    public const int StarterSeeds = 8;
    /// <summary>The people a new town starts with (decision 530).</summary>
    public const int Founders = 5;
    public static readonly string[] StarterCrops = { "spelt", "flax", "turnip" };
    /// <summary>The chance digging a block of soil turns up a flint, and how much flint is enough.</summary>
    public const double FlintChance = 0.05;
    public const int FlintWanted = 32;
    public const string SeedSite = "wild crops";
    /// <summary>Branches are broken for sticks while the town holds fewer than this, stored or carried (decision 537).</summary>
    public const int SticksWanted = 24;

    /// <summary>The rocks the game lets a tool head be knapped from, besides flint.</summary>
    public static readonly string[] ToolRocks = { "granite", "andesite", "basalt", "chert", "obsidian", "peridotite" };
    private static readonly string[] StoneTools = { "axe", "knife", "shovel", "hoe", "spear" };

    /// <summary>The same tool made of stone, one for each rock; nothing for recipes that are not flint tools.</summary>
    public static IEnumerable<Recipe> InStone(Recipe r) => !StoneTools.Contains(r.Id) ? Enumerable.Empty<Recipe>()
        : ToolRocks.Select(rock => r with
        {
            Name = r.Name.Replace("Flint", "Stone"),
            Output = r.Output.Replace("flint", rock),
            Inputs = r.Inputs.Select(i => i.Matches("game:flint") ? Ingredient.Of(i.Quantity, "game:stone-" + rock) : i).ToArray(),
        });
}
