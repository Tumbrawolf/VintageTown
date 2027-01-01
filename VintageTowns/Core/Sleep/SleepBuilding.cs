using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Sleep;

/// <summary>One thing still to be put into the building a sleeping town has staked out, in the order a builder gets to it.</summary>
[ProtoContract]
public sealed class SleepPiece
{
    /// <summary>For a block to be dug out: what stood there, so nothing else is cleared.</summary>
    [ProtoMember(13)] public string Block = "";
    [ProtoMember(1)] public int X;
    [ProtoMember(2)] public int Y;
    [ProtoMember(3)] public int Z;
    /// <summary>"floor", "wall", "door", "roof", "ridge" or "bed".</summary>
    [ProtoMember(4)] public string Kind = "";
    /// <summary>For a floor column: the packed earth it takes, and the ground as it stood.</summary>
    [ProtoMember(5)] public int Earth;
    [ProtoMember(6)] public int Ground;
    /// <summary>The way a door faces, a bed's foot lies or a roof rises; and a roof piece's height.</summary>
    [ProtoMember(7)] public int Side;
    [ProtoMember(8)] public int Up;
    [ProtoMember(9)] public bool Done;
    /// <summary>What was taken from stores for it, and how much: goes back if it cannot be placed.</summary>
    [ProtoMember(10)] public string Used = "";
    [ProtoMember(11)] public int Amount;
    /// <summary>What cutting the ground down for a floor gives.</summary>
    [ProtoMember(12)] public Dictionary<string, int> Yield = new();
}

/// <summary>
/// A sleeping town's building (decision 667): the floor, walls, doors, roof and beds still wanted on the site it had staked were listed
/// as it fell asleep. Builders work down the list with the town's own materials, making them by the same recipes as awake, and wait
/// where one is lacking.
/// </summary>
public static class SleepBuilding
{
    /// <summary>Measured from awake towns on days they had materials: what one builder puts up in a day.</summary>
    public const int PiecesABuilderADay = 100;
    /// <summary>The most dry grass gathered ahead for a roof and beds.</summary>
    public const int MostGrass = 400;

    /// <summary>Returns the pieces put up.</summary>
    public static int Run(Ledger ledger, SleepTown town)
    {
        // Builders leave off to gather when food is short
        if (SleepForage.FoodInStore(ledger, town) < SleepForage.UrgentDays) return 0;
        int done = 0, budget = town.Builders * PiecesABuilderADay;
        foreach (var piece in town.Pieces)
        {
            if (done >= budget) break;
            if (piece.Done) continue;
            if (!Supply(ledger, town, piece)) break;   // the next stage waits for this one
            foreach (var (item, count) in piece.Yield) ledger.Add(item, count);
            piece.Done = true;
            done++;
        }
        return done;
    }

    /// <summary>Takes what a piece is made of out of stores, making it first if need be. False, and the piece left, if there is not enough.</summary>
    private static bool Supply(Ledger ledger, SleepTown town, SleepPiece piece)
    {
        switch (piece.Kind)
        {
            case "tree":   // felled before anything goes down where it stands
                return ledger.Has("game:axe-*");
            case "floor":
                if (piece.Earth == 0) return true;
                while (Held(ledger, "game:packeddirt") < piece.Earth && Craft(ledger, "packeddirt")) { }
                return Take(ledger, piece, "game:packeddirt", piece.Earth);
            case "wall":
                if (Take(ledger, piece, "game:plank-*", Building.WallPlan.PlanksPerBlock)) return true;
                if (Take(ledger, piece, "game:rammed-*", 1) || Take(ledger, piece, "game:cobblestone-*", 1)) return true;
                while (Held(ledger, "game:packeddirt") < 6 && Craft(ledger, "packeddirt")) { }
                if (Craft(ledger, "rammed")) return Take(ledger, piece, "game:rammed-*", 1);
                foreach (var rock in Masonry.Rocks)
                    if (Craft(ledger, "cobble-" + rock)) return Take(ledger, piece, "game:cobblestone-*", 1);
                if (town.FreeMortar)
                    foreach (var rock in Masonry.Rocks)
                        if (SleepDay.Make(ledger, Recipes.DryCobble(rock))) return Take(ledger, piece, "game:cobblestone-*", 1);
                return false;
            case "door":
                if (Take(ledger, piece, "game:door-crude", 1)) return true;
                return Craft(ledger, "door") && Take(ledger, piece, "game:door-crude", 1);
            case "roof":
                return Part(ledger, piece, "game:slantedroofing-thatch-*", "roof", 2);
            case "ridge":
                return Part(ledger, piece, "game:slantedroofingridge-thatch-*", "ridge", 3);
            case "bed":
                return Part(ledger, piece, "game:bed-hay-head-*", "bed", 3);
            default:
                return false;
        }
    }

    /// <summary>A roof piece or bed from stores, or made of hay, and the hay of dry grass first.</summary>
    private static bool Part(Ledger ledger, SleepPiece piece, string pattern, string recipe, int hay)
    {
        if (Take(ledger, piece, pattern, 1)) return true;
        // Thatch cut from tule does for a roof as it stands, which leaves the dry grass for the beds
        if (Recipes.Find(recipe) is { } plain && Recipes.OtherWays(plain).Any(way => SleepDay.Make(ledger, way))) return Take(ledger, piece, pattern, 1);
        while (Held(ledger, "game:hay-normal-ud") < hay && Craft(ledger, "hay")) { }
        return Craft(ledger, recipe) && Take(ledger, piece, pattern, 1);
    }

    private static int Held(Ledger ledger, string pattern) => ledger.Stock.Where(e => e.Value > 0 && Recipes.Match(pattern, e.Key)).Sum(e => e.Value);

    /// <summary>All of it from one kind, as one wall is of one wood.</summary>
    internal static bool Take(Ledger ledger, SleepPiece piece, string pattern, int count)
    {
        var code = ledger.Stock.Where(e => e.Value >= count && Recipes.Match(pattern, e.Key)).OrderByDescending(e => e.Value).ThenBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => e.Key).FirstOrDefault();
        if (code == null || !ledger.Take(Ingredient.Of(count, code))) return false;
        piece.Used = code;
        piece.Amount = count;
        return true;
    }

    private static bool Craft(Ledger ledger, string id) => Recipes.Find(id) is { } recipe && SleepDay.Make(ledger, Recipes.Way(recipe, ledger.Stock));

    private static int Short(Ledger ledger, SleepTown town, string kind, string pattern) =>
        Math.Max(0, town.Pieces.Count(p => !p.Done && p.Kind == kind) - Held(ledger, pattern));

    /// <summary>The hay the roof still wants; 8 thatch or 8 dry grass does for one.</summary>
    private static int RoofHay(Ledger ledger, SleepTown town) => (Short(ledger, town, "roof", "game:slantedroofing-thatch-*") + 3) / 4 * 2
        + (Short(ledger, town, "ridge", "game:slantedroofingridge-thatch-*") + 3) / 4 * 3;

    /// <summary>The thatch still wanted in store for the roof.</summary>
    public static int ThatchFor(Ledger ledger, SleepTown town) => Math.Min(MostGrass, RoofHay(ledger, town) * 8);

    /// <summary>The dry grass still wanted in store for the beds, and for what of the roof there is no thatch for.</summary>
    public static int GrassFor(Ledger ledger, SleepTown town)
    {
        int roof = Math.Max(0, RoofHay(ledger, town) * 8 - Held(ledger, "game:thatch"));
        int beds = Short(ledger, town, "bed", "game:bed-hay-head-*") * 3 * 8;
        return Math.Min(MostGrass, Math.Max(0, roof + beds - Held(ledger, "game:hay-normal-ud") * 8));
    }
}
