using System;
using System.Collections.Generic;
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

    /// <summary>Something worked by hand at the anvil (decision 597): what comes of it, how many, from how many ingots of which metal.</summary>
    public record Forged(string Product, int Yield = 1, int Ingots = 1, string Metal = "copper");

    /// <summary>Something to be poured into a mould, and the metal to pour.</summary>
    public record Cast(string Kind, string Metal = "copper");

    public const int NailsKept = 8, ArrowsKept = 9;
    /// <summary>Copper enough for an anvil and a bit over: past this, what makes bronze comes first.</summary>
    public const int CopperPlenty = 200;
    /// <summary>Bronze ingots cast ahead of what is worked from them.</summary>
    public const int BronzeIngots = 4;

    // One of each is kept, after the saw and the hunters' weapons: what counts as having it, and what is worked. {0} is the metal.
    private static readonly (string[] held, string made)[] OneEach =
    {
        (new[] { "knife-generic-{0}", "knifeblade-{0}" }, "knifeblade-{0}"),
        (new[] { "scythe-{0}", "scythehead-{0}" }, "scythehead-{0}"),
        (new[] { "shears-{0}" }, "shears-{0}"), (new[] { "chisel-{0}" }, "chisel-{0}"),
        (new[] { "cleaver-{0}", "cleaverhead-{0}" }, "cleaverhead-{0}"),
        (new[] { "tongsmetal-standard-{0}" }, "tongsmetal-standard-{0}"),
    };

    private static readonly string[] AnyMetal = new[] { "copper" }.Concat(Metals.Bronzes).ToArray();

    /// <summary>
    /// The next thing to work at the anvil in a metal, by how many of each the town has; null when nothing is wanted. A bronze one
    /// stands for a copper one, never the other way round.
    /// </summary>
    public static Forged? NextWork(Func<string, int> count, int hunters, bool bows, string metal = "copper", bool lantern = false, Func<string, int>? users = null)
    {
        var counted = metal == "copper" ? AnyMetal : Metals.Bronzes;
        int Of(params string[] codes) => codes.Sum(c => counted.Sum(m => count(string.Format(c, m))));
        Forged Make(string product, int yield = 1, int ingots = 1) => new(string.Format(product, metal), yield, ingots, metal);
        // Saw first, as planks and crates wait on it; then the hunters carry metal
        if (Of("saw-{0}", "sawblade-{0}") == 0) return Make("sawblade-{0}");
        if (Of("spear-generic-{0}", "spearhead-{0}") < hunters) return Make("spearhead-{0}");
        if (bows && Of("arrow-{0}", "arrowhead-{0}") < ArrowsKept) return Make("arrowhead-{0}", 9);
        foreach (var (held, made) in OneEach)
            if (Of(held) == 0) return Make(made);
        // Then knives and shears for everyone who works with one (decision 637)
        if (users != null)
        {
            if (Of("knife-generic-{0}", "knifeblade-{0}") < users("knife")) return Make("knifeblade-{0}");
            if (Of("shears-{0}") < users("shears")) return Make("shears-{0}");
        }
        // Nails and armour stay copper
        if (metal != "copper") return null;
        if (count("metalnailsandstrips-copper") < NailsKept + (lantern ? Lanterns.Nails : 0)) return Make("metalnailsandstrips-{0}", 4);
        if (lantern && count("metalplate-copper") < Lanterns.Plates) return Make("metalplate-{0}", 1, 2);
        // Metal for helmets, only out of a full stock of ingots
        if (count("ingot-copper") < IngotsKept) return null;
        if (count("metalchain-copper") < 3) return Make("metalchain-{0}", 1, 2);
        if (count("metalplate-copper") < 3) return Make("metalplate-{0}", 1, 2);
        return count("metalscale-copper") < 2 ? Make("metalscale-{0}", 2, 2) : null;
    }

    /// <summary>The item a mould of this kind turns out.</summary>
    public static string Product(string kind, string metal = "copper") => kind switch
    {
        "anvil" => "anvil-" + metal, "ingot" => "ingot-" + metal, "lamellae" => "metallamellae-" + metal, "blade-falx" => "bladehead-falx-" + metal,
        _ => kind + "head-" + metal,
    };

    /// <summary>The bronze there is metal enough for, for a cast of this many nuggets; null when there is none.</summary>
    public static string? Bronze(Func<string, int> metalHeld, int nuggets = Nuggets) =>
        Metals.Alloys.FirstOrDefault(a => Melt(a.Metal, nuggets).All(p => metalHeld(p.metal) >= p.nuggets))?.Metal;

    /// <summary>The nuggets of each metal that go in the crucible.</summary>
    public static List<(string metal, int nuggets)> Melt(string metal, int nuggets) =>
        Metals.Alloys.FirstOrDefault(a => a.Metal == metal) is { } alloy
            ? alloy.Parts.Select(p => (p.Part, p.Nuggets * nuggets / Nuggets)).ToList()
            : new List<(string, int)> { (metal, nuggets) };

    /// <summary>
    /// What to cast next, by how many of each the town has: the tools, a prospecting pick, a few ingots, then the metal for an anvil
    /// is saved up. With an anvil and the metal for a bronze, the tools and falx again in bronze and ingots to work; then copper
    /// ingots, falx blades and armour plates. Null when there is nothing wanted.
    /// </summary>
    public static Cast? NextCast(Func<string, int> count, Func<string, int>? metalHeld = null, int hunters = 0, bool bows = false, Func<string, int>? users = null)
    {
        users ??= _ => 1;
        int Any(string code) => AnyMetal.Sum(m => count(string.Format(code, m)));
        if (NextTool(p => count(p) > 0) is { } tool) return new(tool);
        if (Any("prospectingpick-{0}") + Any("prospectingpickhead-{0}") == 0) return new("prospectingpick");
        if (count("anvil-copper") == 0) return new(count("ingot-copper") < IngotsFirst ? "ingot" : "anvil");
        if (metalHeld != null && Bronze(metalHeld) is { } bronze)
        {
            if (NextTool(p => count(p) > 0, Metals.Bronzes) is { } better) return new(better, bronze);
            if (Lacking(count, users, Metals.Bronzes) is { } another) return new(another, bronze);
            if (Metals.Bronzes.Sum(m => count("blade-falx-" + m) + count("bladehead-falx-" + m)) < FalxKept) return new("blade-falx", bronze);
            if (Metals.Bronzes.Sum(m => count("ingot-" + m)) < BronzeIngots && NextWork(count, hunters, bows, bronze, users: users) != null) return new("ingot", bronze);
        }
        // A cast tool for each person who uses that kind, once the first of each and the anvil are had (decision 637)
        if (Lacking(count, users) is { } short_) return new(short_);
        if (count("ingot-copper") < IngotsKept) return new("ingot");
        if (Any("blade-falx-{0}") + Any("bladehead-falx-{0}") < FalxKept) return new("blade-falx");
        return count("metallamellae-copper") < LamellaeKept ? new("lamellae") : null;
    }

    /// <summary>Charcoal put on for one melt, the least worth starting with, and what is kept in store.</summary>
    public const int FuelPerMelt = 8, FuelLeast = 4, CharcoalWanted = 16;

    /// <summary>A charcoal pit holds two piles of firewood, under a fifth piece of work: the game's pit, built like a firepit on them.</summary>
    public const int PitPiles = 2, PileFirewood = 32, PitTopFirewood = 4;

    /// <summary>All the firewood one burn takes.</summary>
    public const int PitFirewood = PitPiles * PileFirewood + PitTopFirewood;

    /// <summary>Game hours after which a pit still burning is given up on.</summary>
    public const int PitGiveUpHours = 72;

    /// <summary>A nugget of a metal the town works, or of the one asked for.</summary>
    public static bool IsNugget(string path, string? metal = null) =>
        path.StartsWith("nugget-") && Metals.Of(path) is { } of && (metal == null || of == metal);

    /// <summary>The first cast tool there are fewer of, made or still a head, than people who use it; null when there are enough.</summary>
    public static string? Lacking(Func<string, int> count, Func<string, int> users, string[]? metals = null) =>
        Kinds.FirstOrDefault(kind => (metals ?? AnyMetal).Sum(m => count(kind + "-" + m) + count(kind + "head-" + m) + (kind == "axe" ? count("axe-felling-" + m) : 0)) < users(kind));

    /// <summary>The first tool the town has none of in any of these metals, neither made nor cast; null when it has them all.</summary>
    public static string? NextTool(Func<string, bool> has, string[]? metals = null)
    {
        foreach (var kind in Kinds)
            if (!(metals ?? AnyMetal).Any(m => has(kind + "-" + m) || has(kind + "head-" + m) || kind == "axe" && has("axe-felling-" + m))) return kind;
        return null;
    }
}
