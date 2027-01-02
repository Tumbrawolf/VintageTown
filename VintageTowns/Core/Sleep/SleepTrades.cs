using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Sleep;

/// <summary>One of a sleeping town's tanning barrels, as it stood and as it has been worked since.</summary>
[ProtoContract]
public sealed class SleepBarrel
{
    [ProtoMember(1)] public int Use;
    [ProtoMember(2)] public string Liquid = "";
    [ProtoMember(3)] public int Litres;
    /// <summary>What is soaking or lies finished in it, by item path.</summary>
    [ProtoMember(4)] public string Solid = "";
    [ProtoMember(5)] public int Count;
    [ProtoMember(6)] public bool Sealed;
    [ProtoMember(7)] public int DaysLeft;
    [ProtoMember(8)] public bool Changed;
    [ProtoMember(9)] public int X;
    [ProtoMember(10)] public int Y;
    [ProtoMember(11)] public int Z;
}

/// <summary>A skep with bees in it: the days until there is honeycomb in it.</summary>
[ProtoContract]
public sealed class SleepHive
{
    [ProtoMember(1)] public int DaysLeft;
    [ProtoMember(2)] public int Comb = 3;
    [ProtoMember(3)] public bool Taken;
    [ProtoMember(4)] public int X;
    [ProtoMember(5)] public int Y;
    [ProtoMember(6)] public int Z;
}

/// <summary>
/// A sleeping town's potter, smith, tailor and beekeeper (decision 669), by the same rules and recipes as awake: kilns fired, ore
/// crushed, cast and worked, hides tanned in the barrels it has, coats made and honey taken.
/// </summary>
public static class SleepTrades
{
    // What one pair of hands gets through in a day; set by eye, not measured
    public const int ShapesADay = 12, CastsADay = 2, AnvilADay = 2, TanningADay = 4;
    /// <summary>Charcoal from one pit, as the game gave in the test towns.</summary>
    public const int CharcoalAPit = 15;
    /// <summary>Days from one taking of honey to the next from the same skep; set by eye.</summary>
    public const int HiveDays = 14;

    // ---- the potter ----

    private static readonly string[] Clays = { "blue", "red", "fire" };

    /// <summary>Returns the pieces shaped and fired.</summary>
    public static int Potter(Ledger ledger, SleepTown town)
    {
        if (town.Potters == 0 || town.Kilns == 0) return 0;
        int done = 0;
        int Fired(string pattern) => SleepSupply.Held(ledger, pattern) + town.InKiln.Where(e => Recipes.Match(pattern, e.Key)).Sum(e => e.Value);
        var wares = Pottery.Wares(town.Mouths, town.Tiles, town.Bricks);
        bool CanShape(string id) => Clays.Any(c => Recipes.Find(id + "-" + c) is { } r && Recipes.Missing(r, ledger.Stock).Count == 0);
        for (int kiln = 0; kiln < Math.Min(town.Kilns, Pottery.Kilns); kiln++)
        {
            int jugs = Fired("game:jug-*-fired"), vessels = Fired("game:storagevessel-*-fired"), pots = Fired("game:claypot-*-fired");
            int rawJugs = SleepSupply.Held(ledger, "game:jug-*-raw"), rawVessels = SleepSupply.Held(ledger, "game:storagevessel-*-raw"), rawPots = SleepSupply.Held(ledger, "game:claypot-*-raw");
            // A crucible or mould the smith waits on is fired before any more pots
            var smithware = town.Smiths == 0 ? null : ledger.Stock.Keys.FirstOrDefault(k => ledger.Stock[k] > 0
                && (k.StartsWith("game:crucible-") || k.StartsWith("game:toolmold-") || k.StartsWith("game:ingotmold-")) && k.Contains("-raw"));
            var load = smithware != null ? Pottery.SmithLoad(smithware.Substring("game:".Length))
                : Pottery.NextLoad(jugs, rawJugs, vessels, rawVessels, CanShape("jug"), pots, rawPots, CanShape("pot"));
            if (load == null && wares.FirstOrDefault(w => Fired(w.Fired) < w.Keep && SleepSupply.Held(ledger, w.Raw) is var raw and > 0 && (raw >= w.PerKiln || !CanShape(w.Id))) is { } due)
                load = Pottery.WareLoad(due, Math.Min(SleepSupply.Held(ledger, due.Raw), due.PerKiln));
            if (load == null) break;
            int fired = Fire(ledger, town, load);
            if (fired == 0) break;
            done += fired;
        }
        // Then more are shaped for what is short: the smith's needs first
        for (int shaped = 0; shaped < town.Potters * ShapesADay; shaped++)
        {
            int jugs = Fired("game:jug-*-fired") + SleepSupply.Held(ledger, "game:jug-*-raw");
            int vessels = Fired("game:storagevessel-*-fired") + SleepSupply.Held(ledger, "game:storagevessel-*-raw");
            int pots = Fired("game:claypot-*-fired") + SleepSupply.Held(ledger, "game:claypot-*-raw");
            var wanted = SmithWants(ledger, town).Concat(Pottery.Wanted(jugs, vessels, pots))
                .Concat(wares.Where(w => Fired(w.Fired) + SleepSupply.Held(ledger, w.Raw) < w.Keep).SelectMany(w => Clays.Select(c => w.Id + "-" + c)));
            if (!wanted.Any(id => Recipes.Find(id) is { } shape && SleepDay.Make(ledger, shape))) break;
            done++;
        }
        return done;
    }

    /// <summary>One kiln: fuel split if need be, and each raw piece comes out fired. Returns how many.</summary>
    private static int Fire(Ledger ledger, SleepTown town, Recipe load)
    {
        var raw = load.Inputs[0];
        foreach (var input in load.Inputs.Skip(1))
            if (!SleepSupply.Have(ledger, input)) return 0;
        if (ledger.Count(raw) < raw.Quantity) return 0;
        int done = 0;
        for (int i = 0; i < raw.Quantity; i++)
        {
            if (SleepSupply.TakeOne(ledger, raw.Matches) is not { } code) break;
            ledger.Add(town.Fired.GetValueOrDefault(code) ?? code.Replace("-raw", "-fired"), 1);
            done++;
        }
        foreach (var input in load.Inputs.Skip(1)) ledger.Take(input);
        return done;
    }

    // ---- the smith ----

    private static readonly string[] AllMetals = new[] { "copper" }.Concat(Metals.Bronzes).ToArray();

    private static int Count(Ledger ledger, SleepTown town, string path) =>
        ledger.Stock.GetValueOrDefault("game:" + path) + (path == "anvil-copper" && town.AnvilDown ? 1 : 0);

    private static int MetalHeld(Ledger ledger, SleepTown town, string metal) =>
        ledger.Stock.Where(e => e.Value > 0).Sum(e => Smithing.IsNugget(e.Key.Substring(e.Key.IndexOf(':') + 1), metal) ? e.Value
            : town.Chunks.TryGetValue(e.Key, out int each) && Metals.Of(e.Key.Substring(e.Key.IndexOf(':') + 1)) == metal ? e.Value * each : 0);

    private static Smithing.Cast? NextCast(Ledger ledger, SleepTown town) =>
        Smithing.NextCast(p => Count(ledger, town, p), m => MetalHeld(ledger, town, m), town.Hunters, Count(ledger, town, "bow-simple") + Count(ledger, town, "bow-long") > 0,
            kind => town.Users.GetValueOrDefault(kind, 1));

    private static bool IsMouldFor(string code, string kind) => kind == "ingot" ? code.StartsWith("game:ingotmold-") && code.EndsWith("-fired")
        : code.StartsWith("game:toolmold-") && code.Contains("-fired-") && code.EndsWith("-" + kind);

    private static IEnumerable<string> SmithWants(Ledger ledger, SleepTown town)
    {
        if (town.Smiths == 0) yield break;
        if (!ledger.Stock.Any(e => e.Value > 0 && e.Key.StartsWith("game:crucible-")))
            foreach (var c in Clays) yield return "crucible-" + c;
        if (NextCast(ledger, town)?.Kind is { } kind && town.Mould != kind
            && !ledger.Stock.Any(e => e.Value > 0 && (kind == "ingot" ? e.Key.StartsWith("game:ingotmold-") : e.Key.StartsWith("game:toolmold-") && e.Key.EndsWith("-" + kind))))
            foreach (var c in Clays) yield return kind == "ingot" ? "ingotmold-" + c : $"mould-{kind}-{c}";
    }

    /// <summary>Returns the pieces of metalwork done.</summary>
    public static int Smith(Ledger ledger, SleepTown town)
    {
        if (town.Smiths == 0) return 0;
        int done = 0;
        // Heads become tools
        foreach (var kind in Smithing.Hafted)
            foreach (var metal in AllMetals)
                while (Recipes.Find(metal + "-" + kind) is { } haft && SleepSupply.Craft(ledger, haft)) done++;

        bool hammer = ledger.Has("game:hammer-*");
        // At the anvil
        if (hammer && (town.AnvilDown || ledger.Has("game:anvil-copper")))
            for (int i = 0; i < town.Smiths * AnvilADay; i++)
            {
                if (NextWork(ledger, town) is not { } work || SleepSupply.Held(ledger, "game:ingot-" + work.Metal) < work.Ingots) break;
                if (!SleepSupply.Have(ledger, Ingredient.Of(1, "game:charcoal"))) break;
                if (!ledger.Has("game:tongs") && !ledger.Has("game:tongsmetal-*") && !SleepSupply.Craft(ledger, "tongs")) break;
                ledger.Take(Ingredient.Of(work.Ingots, "game:ingot-" + work.Metal));
                ledger.Take(Ingredient.Of(1, "game:charcoal"));
                ledger.Add("game:" + work.Product, work.Yield);
                done++;
            }

        if (!town.Forge || NextCast(ledger, town) == null) return done;
        // A pit of charcoal a day while there is casting to do
        if (ledger.Stock.GetValueOrDefault("game:charcoal") < Smithing.CharcoalWanted && SleepSupply.Have(ledger, Ingredient.Of(Smithing.PitFirewood, "game:firewood")))
        {
            ledger.Take(Ingredient.Of(Smithing.PitFirewood, "game:firewood"));
            ledger.Add("game:charcoal", CharcoalAPit);
        }
        for (int i = 0; i < town.Smiths * CastsADay; i++)
        {
            if (NextCast(ledger, town) is not { } cast) break;
            if (!ledger.Has("game:crucible-*-fired")) break;
            if (town.Mould != cast.Kind && !ledger.Stock.Any(e => e.Value > 0 && IsMouldFor(e.Key, cast.Kind))) break;
            var parts = Smithing.Melt(cast.Metal, Smithing.NuggetsFor(cast.Kind));
            foreach (var (metal, nuggets) in parts) Crush(ledger, town, metal, nuggets, hammer);
            if (parts.Any(p => Nuggets(ledger, p.metal) < p.nuggets) || ledger.Stock.GetValueOrDefault("game:charcoal") < Smithing.FuelLeast) break;
            foreach (var (metal, nuggets) in parts)
                for (int n = 0; n < nuggets; n++)
                    SleepSupply.TakeOne(ledger, c => Smithing.IsNugget(c.Substring(c.IndexOf(':') + 1), metal));
            ledger.Take(Ingredient.Of(Math.Min(Smithing.FuelPerMelt, ledger.Stock.GetValueOrDefault("game:charcoal")), "game:charcoal"));
            ledger.Add("game:" + Smithing.Product(cast.Kind, cast.Metal), 1);
            done++;
        }
        return done;
    }

    private static Smithing.Forged? NextWork(Ledger ledger, SleepTown town)
    {
        Func<string, int> count = p => Count(ledger, town, p);
        bool bows = count("bow-simple") + count("bow-long") > 0;
        Func<string, int> users = kind => town.Users.GetValueOrDefault(kind, 1);
        foreach (var bronze in Metals.Bronzes)
            if (count("ingot-" + bronze) > 0 && Smithing.NextWork(count, town.Hunters, bows, bronze, users: users) is { } better) return better;
        return Smithing.NextWork(count, town.Hunters, bows, lantern: town.Lantern, users: users);
    }

    private static int Nuggets(Ledger ledger, string metal) =>
        ledger.Stock.Where(e => e.Value > 0 && Smithing.IsNugget(e.Key.Substring(e.Key.IndexOf(':') + 1), metal)).Sum(e => e.Value);

    private static void Crush(Ledger ledger, SleepTown town, string metal, int wanted, bool hammer)
    {
        while (hammer && Nuggets(ledger, metal) < wanted)
        {
            if (SleepSupply.TakeOne(ledger, c => town.Chunks.ContainsKey(c) && Metals.Of(c.Substring(c.IndexOf(':') + 1)) == metal) is not { } chunk) return;
            ledger.Add("game:nugget-" + Metals.NuggetOf(Metals.Mineral(chunk.Substring(chunk.IndexOf(':') + 1))), town.Chunks[chunk]);
        }
    }

    // ---- the tailor ----

    private static int DaysToSoak(SleepBarrel b) => b.Solid.StartsWith("hide-raw-") && b.Liquid is "limewater" or "borax" ? 1
        : b.Solid.StartsWith("hide-scraped-") && b.Liquid == "weaktannin" ? 3
        : b.Solid.StartsWith("hide-prepared-") && b.Liquid == "strongtannin" ? 5
        : b.Solid.StartsWith("log-") && b.Liquid is "water" or "weaktannin" ? 1 : 0;

    private static int LeatherFrom(string size) => size switch { "small" => 1, "medium" => 2, "large" => 3, _ => 5 };

    /// <summary>A day of a sealed barrel; when its time is up it holds what the game's barrel recipes make of it.</summary>
    public static void Soak(SleepBarrel barrel)
    {
        if (!barrel.Sealed || --barrel.DaysLeft > 0) return;
        barrel.Sealed = false;
        barrel.Changed = true;
        if (barrel.Solid.StartsWith("log-"))
        {
            barrel.Liquid = barrel.Liquid == "water" ? "weaktannin" : "strongtannin";
            (barrel.Solid, barrel.Count) = ("", 0);
            return;
        }
        string size = barrel.Solid.Substring(barrel.Solid.LastIndexOf('-') + 1);
        int each = Tanning.LitresFor(size), used = Math.Min(barrel.Count, barrel.Litres / each);
        barrel.Litres -= used * each;
        if (barrel.Litres == 0) barrel.Liquid = "";
        if (barrel.Solid.StartsWith("hide-raw-")) (barrel.Solid, barrel.Count) = ("hide-soaked-" + size, used);
        else if (barrel.Solid.StartsWith("hide-scraped-")) (barrel.Solid, barrel.Count) = ("hide-prepared-" + size, used);
        else (barrel.Solid, barrel.Count) = ("leather-normal-plain", used * LeatherFrom(size));
    }

    /// <summary>Returns the coats made.</summary>
    public static int Tailor(Ledger ledger, SleepTown town)
    {
        foreach (var barrel in town.Barrels) Soak(barrel);
        if (town.Tailors == 0) return 0;
        int coats = 0;
        foreach (var person in town.Coatless.ToList())
            foreach (var kind in Tailoring.Coats)
            {
                var coat = Recipes.Find("coat-" + kind)!;
                // The coat is put on, not stored: only what it takes is used up
                if (!coat.Inputs.All(i => SleepSupply.Have(ledger, i)) || !coat.Inputs.All(i => ledger.Count(i) >= i.Quantity)) continue;
                foreach (var input in coat.Inputs) ledger.Take(input);
                town.Coats[person] = kind;
                town.Coatless.Remove(person);
                coats++;
                break;
            }
        for (int turn = 0; turn < town.Tailors * TanningADay && Tan(ledger, town); turn++) { }
        foreach (var size in Tanning.Sizes)
            while (Recipes.Find("scrape-" + size) is { } scrape && SleepDay.Make(ledger, scrape)) { }
        return coats;
    }

    /// <summary>One visit to a barrel or the quern. False when there is nothing to do.</summary>
    private static bool Tan(Ledger ledger, SleepTown town)
    {
        var stock = ledger.Stock.Where(e => e.Value > 0 && e.Key.StartsWith("game:")).ToDictionary(e => e.Key.Substring(5), e => e.Value);
        // With leather enough and everyone in a coat, the raw hides are left for pelts
        if (town.Coatless.Count == 0 && stock.GetValueOrDefault("leather-normal-plain") >= Tailoring.LeatherWanted)
            foreach (var key in stock.Keys.Where(k => k.StartsWith("hide-raw-")).ToList()) stock.Remove(key);
        var barrels = town.Barrels.ToDictionary(b => b.Use, b => new Tanning.Barrel(b.Liquid, b.Litres, b.Solid, b.Sealed));
        if (Tanning.Next(barrels, stock, town.Quern) is not { } job || job.Litres > 0 && !town.Water) return false;
        if (job.Kind == Tanning.Kind.Grind)
        {
            int many = Math.Min(job.ReagentCount, stock.GetValueOrDefault(job.Reagent));
            if (many == 0 || Tanning.Ground(job.Reagent) is not { } made) return false;
            ledger.Take(Ingredient.Of(many, "game:" + job.Reagent));
            ledger.Add("game:" + made.product, many * made.per);
            return true;
        }
        var at = town.Barrels.First(b => b.Use == job.Barrel);
        at.Changed = true;
        if (job.Kind == Tanning.Kind.Empty) { (at.Liquid, at.Litres) = ("", 0); return true; }
        if (job.Kind == Tanning.Kind.TakeOut)
        {
            ledger.Add("game:" + at.Solid, at.Count);
            (at.Solid, at.Count) = ("", 0);
            return true;
        }
        if (job.ReagentCount > 0 && stock.GetValueOrDefault(job.Reagent) < job.ReagentCount || job.SolidCount > 0 && stock.GetValueOrDefault(job.Solid) < job.SolidCount) return false;
        if (job.Litres > 0)
        {
            if (job.ReagentCount > 0) ledger.Take(Ingredient.Of(job.ReagentCount, "game:" + job.Reagent));
            (at.Litres, at.Liquid) = ((at.Liquid == job.Liquid ? at.Litres : 0) + job.Litres, job.Liquid);
        }
        if (job.SolidCount > 0)
        {
            ledger.Take(Ingredient.Of(job.SolidCount, "game:" + job.Solid));
            (at.Solid, at.Count) = (job.Solid, job.SolidCount);
        }
        if (!job.Seal) return true;
        at.DaysLeft = DaysToSoak(at);
        if (at.DaysLeft > 0) at.Sealed = true;
        else if (at.Solid != "")
        {
            // Nothing would come of it: taken back out
            ledger.Add("game:" + at.Solid, at.Count);
            (at.Solid, at.Count) = ("", 0);
            return false;
        }
        return true;
    }

    // ---- the bees ----

    /// <summary>Honey is taken from every ripe skep but the last, which fills the others; each taking uses up a skep. Returns the comb.</summary>
    public static int Bees(Ledger ledger, SleepTown town)
    {
        foreach (var hive in town.Hives) hive.DaysLeft = Math.Max(0, hive.DaysLeft - 1);
        if (!town.Beekeeper || town.Hives.Count < 2) return 0;
        int comb = 0;
        // The first is the one left standing
        foreach (var hive in town.Hives.Skip(1))
        {
            if (hive.DaysLeft > 0 || !town.Storehouse && Stockpile.Full(ledger.Stock.ToDictionary(e => e.Key.Substring(e.Key.IndexOf(':') + 1), e => e.Value), "honeycomb")) continue;
            if (SleepSupply.Held(ledger, "game:skep-*-empty-*") == 0 && !SleepSupply.Craft(ledger, "skep") && !SleepSupply.Craft(ledger, "skep-papyrus")) break;
            SleepSupply.TakeOne(ledger, c => Recipes.Match("game:skep-*-empty-*", c));
            ledger.Add(Cooking.Comb, hive.Comb);
            comb += hive.Comb;
            hive.DaysLeft = HiveDays;
            hive.Taken = true;
        }
        return comb;
    }
}
