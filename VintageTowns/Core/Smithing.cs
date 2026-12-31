using System;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>The town's copper work (decision 578): surface nuggets to a pick, then the other tools. Pure rules.</summary>
public static class Smithing
{
    /// <summary>The tools a town casts, one of each, the pick first since it is what opens the mine and the hammer what crushes its ore.</summary>
    public static readonly string[] Kinds = { "pickaxe", "hammer", "axe", "shovel", "hoe" };

    /// <summary>Twenty nuggets are one tool head's metal, or an ingot; an anvil takes nine of those.</summary>
    public const int Nuggets = 20, AnvilNuggets = 180;

    public static int NuggetsFor(string? cast) => cast == "anvil" ? AnvilNuggets : Nuggets;

    /// <summary>What is cast beyond the tools (decisions 595, 597): the ingots kept before and after there is an anvil, and the rest.</summary>
    public const int IngotsFirst = 4, IngotsKept = 10, FalxKept = 2, LamellaeKept = 11;

    /// <summary>Cast and worked heads that are hafted onto a stick.</summary>
    public static readonly string[] Hafted = { "pickaxe", "hammer", "axe", "shovel", "hoe", "prospectingpick", "blade-falx", "saw", "spear", "arrow", "knife", "scythe", "cleaver" };

    /// <summary>Something worked by hand at the anvil (decision 597): what comes of it, how many, from how many ingots.</summary>
    public record Forged(string Product, int Yield = 1, int Ingots = 1);

    // One of each is kept, after the saw and the hunters' weapons: what counts as having it, and what is worked
    private static readonly (string[] held, string made)[] OneEach =
    {
        (new[] { "knife-generic-copper", "knifeblade-copper" }, "knifeblade-copper"),
        (new[] { "scythe-copper", "scythehead-copper" }, "scythehead-copper"),
        (new[] { "shears-copper" }, "shears-copper"), (new[] { "chisel-copper" }, "chisel-copper"), (new[] { "wrench-copper" }, "wrench-copper"),
        (new[] { "cleaver-copper", "cleaverhead-copper" }, "cleaverhead-copper"),
        (new[] { "tongsmetal-standard-copper" }, "tongsmetal-standard-copper"), (new[] { "crowbar-copper" }, "crowbar-copper"),
    };

    public const int NailsKept = 8, ArrowsKept = 9;

    /// <summary>The next thing to work at the anvil, by how many of each the town has; null when nothing is wanted.</summary>
    public static Forged? NextWork(Func<string, int> count, int hunters, bool bows)
    {
        int Of(params string[] codes) => codes.Sum(count);
        // Saw first, as planks and crates wait on it; then the hunters carry copper
        if (Of("saw-copper", "sawblade-copper") == 0) return new("sawblade-copper");
        if (Of("spear-generic-copper", "spearhead-copper") < hunters) return new("spearhead-copper");
        if (bows && Of("arrow-copper", "arrowhead-copper") < ArrowsKept) return new("arrowhead-copper", 9);
        foreach (var (held, made) in OneEach)
            if (Of(held) == 0) return new(made);
        if (count("metalnailsandstrips-copper") < NailsKept) return new("metalnailsandstrips-copper", 4);
        // Metal for helmets, only out of a full stock of ingots
        if (count("ingot-copper") < IngotsKept) return null;
        if (count("metalchain-copper") < 3) return new("metalchain-copper", 1, 2);
        if (count("metalplate-copper") < 3) return new("metalplate-copper", 1, 2);
        return count("metalscale-copper") < 2 ? new("metalscale-copper", 2, 2) : null;
    }

    /// <summary>The item a mould of this kind turns out.</summary>
    public static string Product(string cast) => cast switch
    {
        "anvil" => "anvil-copper", "ingot" => "ingot-copper", "lamellae" => "metallamellae-copper", "blade-falx" => "bladehead-falx-copper",
        _ => cast + "head-copper",
    };

    /// <summary>
    /// What to cast next, by how many of each the town has: the tools, a prospecting pick, a few ingots, then the metal for an anvil
    /// is saved up; with an anvil, ingots for it, then falx blades and armour plates. Null when there is nothing wanted.
    /// </summary>
    public static string? NextCast(Func<string, int> count)
    {
        if (NextTool(p => count(p) > 0 || p == "axe-copper" && count("axe-felling-copper") > 0) is { } tool) return tool;
        if (count("prospectingpick-copper") + count("prospectingpickhead-copper") == 0) return "prospectingpick";
        if (count("anvil-copper") == 0) return count("ingot-copper") < IngotsFirst ? "ingot" : "anvil";
        if (count("ingot-copper") < IngotsKept) return "ingot";
        if (count("blade-falx-copper") + count("bladehead-falx-copper") < FalxKept) return "blade-falx";
        return count("metallamellae-copper") < LamellaeKept ? "lamellae" : null;
    }

    /// <summary>Charcoal put on for one melt, the least worth starting with, and what is kept in store.</summary>
    public const int FuelPerMelt = 8, FuelLeast = 4, CharcoalWanted = 16;

    /// <summary>A charcoal pit holds two piles of firewood, under a fifth piece of work: the game's pit, built like a firepit on them.</summary>
    public const int PitPiles = 2, PileFirewood = 32, PitTopFirewood = 4;

    /// <summary>All the firewood one burn takes.</summary>
    public const int PitFirewood = PitPiles * PileFirewood + PitTopFirewood;

    /// <summary>Game hours after which a pit still burning is given up on.</summary>
    public const int PitGiveUpHours = 72;

    public static bool IsNugget(string path) => path is "nugget-nativecopper" or "nugget-malachite";

    /// <summary>The first tool the town has none of, neither made nor cast; null when it has them all.</summary>
    public static string? NextTool(Func<string, bool> has)
    {
        foreach (var kind in Kinds)
            if (!has(kind + "-copper") && !has(kind + "head-copper")) return kind;
        return null;
    }
}
