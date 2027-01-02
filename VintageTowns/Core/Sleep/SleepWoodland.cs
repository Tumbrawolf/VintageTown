using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Sleep;

[ProtoContract]
public sealed class SleepSapling
{
    [ProtoMember(1)] public string Wood = "";
    [ProtoMember(2)] public int DaysLeft;
}

/// <summary>The trees a town's woodcutters can reach, counted as it falls asleep.</summary>
[ProtoContract]
public sealed class SleepWoodland
{
    [ProtoMember(1)] public Dictionary<string, int> Standing = new();
    [ProtoMember(2)] public List<SleepSapling> Saplings = new();
    /// <summary>Empty places in the town's forestry, where a seed may be planted.</summary>
    [ProtoMember(3)] public int FreeSpots;
    /// <summary>What a tree of this town's gives, from those it could reach as it fell asleep; 0 = the usual.</summary>
    [ProtoMember(4)] public int LogsEach;
}

/// <summary>
/// A sleeping town's woodland, a tree at a time (decision 662): saplings grow up, and each woodcutter with an axe fells a tree,
/// brings in what it drops and plants one of its seeds, until the town has logs enough.
/// </summary>
public static class SleepForestry
{
    /// <summary>
    /// What a felled tree has been seen to give, over 139 trees in a long test town; used where the town's own trees could not be
    /// read.
    /// </summary>
    public const int LogsATree = 6, SticksATree = 4;

    /// <summary>A felled tree's seeds are taken only while the town is short of them, as when awake.</summary>
    public const int SeedStock = 16;

    /// <summary>Returns the trees felled.</summary>
    public static int Run(Ledger ledger, SleepTown town)
    {
        var wood = town.Woodland;
        foreach (var sapling in wood.Saplings.ToList())
            if (--sapling.DaysLeft <= 0)
            {
                wood.Saplings.Remove(sapling);
                wood.Standing[sapling.Wood] = wood.Standing.GetValueOrDefault(sapling.Wood) + 1;
            }

        int felled = 0;
        for (int i = 0; i < town.Woodcutters * town.TreesAWoodcutterADay && ledger.Has("game:axe-*") && (town.Storehouse || !LogsEnough(ledger)); i++)
        {
            if (wood.Standing.Where(t => t.Value > 0).OrderByDescending(t => t.Value).ThenBy(t => t.Key, System.StringComparer.Ordinal).Select(t => t.Key).FirstOrDefault()
                is not { } kind) break;
            wood.Standing[kind]--;
            ledger.Add("game:log-placed-" + kind + "-ud", wood.LogsEach > 0 ? wood.LogsEach : LogsATree);
            ledger.Add("game:stick", SticksATree);
            string seed = "game:treeseed-" + kind;
            ledger.Add(seed, System.Math.Min(town.SeedsPerTree, SeedStock - ledger.Stock.GetValueOrDefault(seed)));
            if (!Plant(ledger, town, kind)) wood.FreeSpots++;
            felled++;
        }

        // Spare seed goes into the empty places of the forestry
        foreach (var seed in ledger.Stock.Where(s => s.Value > 0 && s.Key.StartsWith("game:treeseed-")).Select(s => s.Key).ToList())
            while (wood.FreeSpots > 0 && Plant(ledger, town, seed.Substring("game:treeseed-".Length)))
                wood.FreeSpots--;
        return felled;
    }

    private static bool Plant(Ledger ledger, SleepTown town, string kind)
    {
        if (!ledger.Take(Ingredient.Of(1, "game:treeseed-" + kind))) return false;
        town.Woodland.Saplings.Add(new SleepSapling { Wood = kind, DaysLeft = town.TreeGrowDays });
        return true;
    }

    private static bool LogsEnough(Ledger ledger) =>
        Stockpile.Full(ledger.Stock.ToDictionary(s => s.Key.Substring(s.Key.IndexOf(':') + 1), s => s.Value), "log-");
}
