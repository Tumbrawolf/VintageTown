using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>
/// Leather the game's way (decision 603), in three of the game's barrels. Raw hides soak in lime water, or borax water, and are
/// scraped with a knife. The scraped hide steeps in weak tannin, made from an oak or acacia log in water, and then in strong
/// tannin, a second log in weak tannin. Each barrel keeps one job, so its liquid is used until it runs out.
/// </summary>
public static class Tanning
{
    public const int Lime = 0, Weak = 1, Strong = 2, Barrels = 3;

    /// <summary>Litres a barrel is filled with: what a bucket, or four jugs, carry in one trip.</summary>
    public const int Fill = 10;

    public static readonly string[] Sizes = { "huge", "large", "medium", "small" };

    public static int LitresFor(string size) => size switch { "small" => 2, "medium" => 4, "large" => 6, _ => 10 };

    /// <summary>What stands in a barrel. Liquid is "", water, limewater, borax, weaktannin or strongtannin; Solid is an item's code path.</summary>
    public record Barrel(string Liquid, int Litres, string Solid, bool Sealed);

    public enum Kind { TakeOut, Empty, Work, Grind }

    /// <summary>
    /// One visit to a barrel, or to the quern: liquid to add (litres of it, and what is spent making it), a solid to put in, and
    /// whether to seal it. For grinding, the reagent is what goes into the quern.
    /// </summary>
    public record Job(Kind Kind, int Barrel = 0, string Liquid = "", int Litres = 0, string Reagent = "", int ReagentCount = 0, string Solid = "", int SolidCount = 0, bool Seal = false);

    private static int Count(IReadOnlyDictionary<string, int> stock, string path) => stock.GetValueOrDefault(path);

    public static bool HasVessels(IReadOnlyDictionary<string, int> stock) =>
        stock.Any(s => s.Key.StartsWith("woodbucket") && s.Value > 0) || stock.Where(s => s.Key.StartsWith("jug-") && s.Key.EndsWith("-fired")).Sum(s => s.Value) >= 4;

    /// <summary>A log the tannin can be made of: the game takes only oak and acacia.</summary>
    public static string? Bark(IReadOnlyDictionary<string, int> stock) =>
        new[] { "log-placed-oak-ud", "log-placed-acacia-ud" }.FirstOrDefault(l => Count(stock, l) > 0);

    /// <summary>What a quern makes of this for the soaking, and how many of it: lime from limestone, chalk, marble and shells, borax powder from borax.</summary>
    public static (string product, int per)? Ground(string path) =>
        path is "stone-limestone" or "stone-chalk" || path.StartsWith("stone-") && path.EndsWith("marble") ? ("lime", 1)
        : path.StartsWith("seashell-") ? ("lime", 2) : path == "ore-borax" ? ("powder-borax", 2) : null;

    /// <summary>
    /// The kinds of find this job would go out to for the tanning, given what the town holds: a gatherer for something to soak
    /// hides with, a woodcutter for bark (decision 604).
    /// </summary>
    public static string[] Errands(string job, IReadOnlyDictionary<string, int> stock)
    {
        if (job == Jobs.Gatherer && Any(stock, "raw") && Count(stock, "lime") == 0 && Count(stock, "powder-borax") < 2 && !stock.Any(s => s.Value > 0 && Ground(s.Key) != null))
            return new[] { Exploration.LimeStone, Exploration.Shells, Exploration.Borax };
        if (job == Jobs.Woodcutter && Any(stock, "raw", "soaked", "scraped", "prepared") && Bark(stock) == null)
            return new[] { Exploration.Oak, Exploration.Acacia };
        return Array.Empty<string>();
    }

    private static bool Any(IReadOnlyDictionary<string, int> stock, params string[] stages) =>
        stages.Any(stage => Sizes.Any(s => Count(stock, $"hide-{stage}-{s}") > 0));

    private static string SizeOf(IReadOnlyDictionary<string, int> stock, string stage, int litres) =>
        Sizes.FirstOrDefault(s => Count(stock, $"hide-{stage}-{s}") > 0 && LitresFor(s) <= litres) ?? "";

    private static Job Put(int barrel, IReadOnlyDictionary<string, int> stock, string stage, string size, int litres) =>
        new(Kind.Work, barrel, Solid: $"hide-{stage}-{size}", SolidCount: Math.Min(Count(stock, $"hide-{stage}-{size}"), litres / LitresFor(size)), Seal: true);

    /// <summary>The next job at one barrel, from what stands in it and what the town holds; null when there is none.</summary>
    public static Job? At(int which, Barrel b, IReadOnlyDictionary<string, int> stock)
    {
        if (b.Sealed) return null;
        if (b.Solid != "")
        {
            // Something left unsealed that should be steeping is sealed; anything else is what the barrel made
            bool waiting = which == Lime ? b.Solid.StartsWith("hide-raw-")
                : which == Weak ? b.Solid.StartsWith("hide-scraped-") || b.Solid.StartsWith("log-")
                : b.Solid.StartsWith("hide-prepared-") || b.Solid.StartsWith("log-");
            return waiting ? new Job(Kind.Work, which, Seal: true) : new Job(Kind.TakeOut, which);
        }
        return which == Lime ? Soak(b, stock) : Tan(which, b, stock);
    }

    private static Job? Soak(Barrel b, IReadOnlyDictionary<string, int> stock)
    {
        if (b.Liquid is not ("" or "limewater" or "borax")) return new Job(Kind.Empty, Lime);
        if (!Any(stock, "raw")) return null;
        if (b.Liquid != "" && SizeOf(stock, "raw", b.Litres) is var ready && ready != "") return Put(Lime, stock, "raw", ready, b.Litres);
        if (!HasVessels(stock)) return null;
        int lime = Math.Min(Fill - b.Litres, Count(stock, "lime")), borax = Math.Min(2, Count(stock, "powder-borax") / 2);
        if (b.Liquid != "borax" && lime > 0 && SizeOf(stock, "raw", b.Litres + lime) != "")
            return new Job(Kind.Work, Lime, "limewater", lime, "lime", lime);
        if (b.Liquid != "limewater" && borax > 0 && SizeOf(stock, "raw", b.Litres + 5 * borax) != "")
            return new Job(Kind.Work, Lime, "borax", 5 * borax, "powder-borax", 2 * borax);
        return null;
    }

    private static Job? Tan(int which, Barrel b, IReadOnlyDictionary<string, int> stock)
    {
        string mine = which == Weak ? "weaktannin" : "strongtannin", takes = which == Weak ? "scraped" : "prepared";
        string? log = Bark(stock);
        if (b.Liquid == mine)
        {
            var size = SizeOf(stock, takes, b.Litres);
            if (size != "") return Put(which, stock, takes, size, b.Litres);
            return Any(stock, takes) ? new Job(Kind.Empty, which) : null;
        }
        // Water waiting for its log, or (for strong tannin) weak tannin waiting for its second
        if (b.Liquid == "water" || which == Strong && b.Liquid == "weaktannin")
        {
            if (b.Litres == Fill) return log == null ? null : new Job(Kind.Work, which, Solid: log, SolidCount: 1, Seal: true);
            return new Job(Kind.Empty, which);
        }
        if (b.Liquid != "") return new Job(Kind.Empty, which);
        bool coming = which == Weak ? Any(stock, "raw", "soaked", "scraped") : Any(stock, "raw", "soaked", "scraped", "prepared");
        return coming && log != null && HasVessels(stock) ? new Job(Kind.Work, which, "water", Fill, Solid: log, SolidCount: 1, Seal: true) : null;
    }

    /// <summary>
    /// The town's next tanning job: empty out what is finished, then the latest stages first, then lime for the soaking ground at
    /// the quern when there is none.
    /// </summary>
    public static Job? Next(IReadOnlyDictionary<int, Barrel> barrels, IReadOnlyDictionary<string, int> stock, bool quern)
    {
        var jobs = barrels.OrderByDescending(b => b.Key).Select(b => At(b.Key, b.Value, stock)).Where(j => j != null).ToList();
        var job = jobs.FirstOrDefault(j => j!.Kind is Kind.TakeOut or Kind.Empty) ?? jobs.FirstOrDefault();
        if (job != null) return job;
        if (quern && barrels.TryGetValue(Lime, out var lime) && !lime.Sealed && lime.Solid == "" && Any(stock, "raw")
            && Count(stock, "lime") == 0 && Count(stock, "powder-borax") < 2
            && stock.FirstOrDefault(s => s.Value > 0 && Ground(s.Key) != null) is { Key: { } from } held)
            return new Job(Kind.Grind, Lime, Reagent: from, ReagentCount: Math.Min(held.Value, Fill));
        return null;
    }
}
