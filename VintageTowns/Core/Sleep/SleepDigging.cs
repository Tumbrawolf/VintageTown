using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Sleep;

/// <summary>One block a sleeping town's diggers or miners would get to next, in the order they would take them.</summary>
[ProtoContract]
public sealed class SleepDig
{
    [ProtoMember(1)] public int X;
    [ProtoMember(2)] public int Y;
    [ProtoMember(3)] public int Z;
    /// <summary>What stands there, so nothing else is cleared on waking.</summary>
    [ProtoMember(4)] public string Block = "";
    [ProtoMember(5)] public string Item = "";
    [ProtoMember(6)] public int Amount;
    /// <summary>Taken whole instead once the town has loose stones enough.</summary>
    [ProtoMember(7)] public string Whole = "";
    /// <summary>A ladder goes in once it is clear, on this side; without one nothing below it can be reached if <see cref="Deep"/>.</summary>
    [ProtoMember(8)] public bool Ladder;
    [ProtoMember(9)] public int Wall;
    [ProtoMember(10)] public bool Deep;
    [ProtoMember(11)] public bool Ore;
    [ProtoMember(12)] public bool Done;
    /// <summary>The ladder taken from stores for it.</summary>
    [ProtoMember(13)] public string Hung = "";
    /// <summary>A torch is stood here once it is clear, and the one taken from stores for it.</summary>
    [ProtoMember(14)] public bool Torch;
    [ProtoMember(15)] public string Lit = "";
    /// <summary>A block of the quarry, listed after the mine's.</summary>
    [ProtoMember(16)] public bool Quarry;
}

/// <summary>
/// A sleeping town's digging and mining (decision 666): the blocks the diggers and miners would have taken next were listed as it
/// fell asleep, and they work down that list with their tools, a day at a time.
/// </summary>
public static class SleepDigging
{
    /// <summary>Measured from awake towns: the blocks one digger, and one miner, clear in a day.</summary>
    public const int BlocksADiggerADay = 50, BlocksAMinerADay = 40;
    /// <summary>The most blocks listed for either, some weeks' work.</summary>
    public const int Listed = 600;

    /// <summary>Returns the blocks dug and the blocks mined.</summary>
    public static (int dug, int mined) Run(Ledger ledger, SleepTown town, int day)
    {
        // Diggers are among those who leave off to gather when food is short
        bool hungry = SleepForage.FoodInStore(ledger, town) < SleepForage.UrgentDays;
        var luck = new Random(unchecked(town.Seed * 131 ^ day * 104729));
        // The cellar comes first, and needs no shovel to start
        int cellar = hungry ? 0 : SleepCellar.Run(ledger, town, town.Diggers * BlocksADiggerADay);
        // Then the roads, and the pits with what is left of the day
        int roads = hungry ? 0 : SleepRoads.Run(ledger, town, town.Diggers * BlocksADiggerADay - cellar);
        town.Paved = roads;
        int dug = cellar + (hungry || !ledger.Has("game:shovel-*") ? 0 : Work(ledger, town.Digs, town.Diggers * BlocksADiggerADay - cellar - roads, luck, true, town.Storehouse));
        int mined = !ledger.Has("game:pickaxe-*") ? 0 : Work(ledger, town.Mines, town.Miners * BlocksAMinerADay, luck, false, town.Storehouse);
        return (dug, mined);
    }

    private static int Work(Ledger ledger, List<SleepDig> list, int budget, Random luck, bool digging, bool keepAll)
    {
        int done = 0;
        bool noWayDown = false;
        int Held(string prefix) => ledger.Stock.Where(e => e.Key.StartsWith(prefix)).Sum(e => e.Value);
        foreach (var at in list)
        {
            if (done >= budget) break;
            if (at.Done || noWayDown && !at.Quarry) continue;
            // The quarry is left once the town has all the rock and loose stone it keeps
            if (at.Quarry && !keepAll && Full(ledger, "game:rock-granite") && Full(ledger, "game:stone-granite")) break;
            // No more soil is dug than the town has a use for
            if (digging && at.Item.StartsWith("game:soil-") && Held("game:soil-") >= Digging.SoilCap) break;
            if (at.Ladder)
            {
                if (ledger.Stock.FirstOrDefault(e => e.Value > 0 && e.Key.StartsWith("game:ladder-")).Key is { } ladder)
                {
                    ledger.Take(Ingredient.Of(1, ladder));
                    at.Hung = ladder;
                }
                else if (at.Deep) { noWayDown = true; continue; }   // there would be no way out of anything lower
            }
            if (at.Torch && ledger.Stock.FirstOrDefault(e => e.Value > 0 && e.Key.StartsWith("game:torch-basic-extinct")).Key is { } torch)
            {
                ledger.Take(Ingredient.Of(1, torch));
                at.Lit = torch;
            }
            at.Done = true;
            done++;
            string item = at.Item;
            int amount = at.Amount;
            if (at.Whole != "" && Held("game:stone-") >= Quarrying.StonesWanted) { item = at.Whole; amount = 1; }
            if (item != "" && (at.Ore || keepAll || !Full(ledger, item))) ledger.Add(item, amount);
            if (digging && item.StartsWith("game:soil-") && luck.NextDouble() < Bootstrap.FlintChance) ledger.Add("game:flint", 1);
        }
        return done;
    }

    private static bool Full(Ledger ledger, string code)
    {
        static string Path(string c) => c.Substring(c.IndexOf(':') + 1);
        return Stockpile.Full(ledger.Stock.ToDictionary(e => Path(e.Key), e => e.Value), Path(code));
    }
}
