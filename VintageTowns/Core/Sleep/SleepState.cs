using System;
using System.Collections.Generic;
using ProtoBuf;

namespace VintageTowns.Core.Sleep;

/// <summary>A tree the woodcutters could reach, noted as the town fell asleep.</summary>
[ProtoContract]
public sealed class SleepTree
{
    [ProtoMember(1)] public int X;
    [ProtoMember(2)] public int Y;
    [ProtoMember(3)] public int Z;
    [ProtoMember(4)] public string Wood = "";
}

/// <summary>Everything kept of a sleeping town (decision 663), saved with it: what was counted as it fell asleep, and what has happened since.</summary>
[ProtoContract]
public sealed class SleepState
{
    /// <summary>The last calendar day that has been lived through.</summary>
    [ProtoMember(1)] public int Day;
    [ProtoMember(2)] public Dictionary<string, int> Start = new();
    [ProtoMember(3)] public Dictionary<string, int> Made = new();
    [ProtoMember(4)] public Dictionary<string, int> Used = new();
    [ProtoMember(5)] public Dictionary<string, double> FoodDays = new();
    [ProtoMember(6)] public List<SleepOrder> Orders = new();
    [ProtoMember(7)] public List<SleepPlot> Plots = new();
    [ProtoMember(8)] public List<CropFacts> Crops = new();
    [ProtoMember(9)] public SleepWoodland Woodland = new();
    [ProtoMember(10)] public List<SleepTree> Trees = new();
    /// <summary>The coldest night of each day of the year, and which days are winter, as the game has them for the town.</summary>
    [ProtoMember(11)] public float[] NightLow = Array.Empty<float>();
    [ProtoMember(12)] public bool[] Winter = Array.Empty<bool>();
    [ProtoMember(13)] public int Farmers;
    [ProtoMember(14)] public int Woodcutters;
    [ProtoMember(15)] public int Mouths;
    [ProtoMember(16)] public double Hungry;
    [ProtoMember(17)] public int Harvested;
    [ProtoMember(18)] public int Felled;
    [ProtoMember(19)] public int SeedsPerTree = 2;
    [ProtoMember(21)] public int FoodWanted = int.MaxValue;
    [ProtoMember(22)] public int OtherWanted = int.MaxValue;
    [ProtoMember(23)] public int Gatherers;
    [ProtoMember(24)] public int Hunters;
    [ProtoMember(25)] public int Helpers;
    [ProtoMember(26)] public List<SleepSpot> Spots = new();
    [ProtoMember(27)] public int Traps;
    [ProtoMember(28)] public int Seed;
    [ProtoMember(29)] public Dictionary<string, int> TrapCatch = new();
    [ProtoMember(30)] public List<string> Bait = new();
    [ProtoMember(31)] public int Picked;
    [ProtoMember(32)] public int Meat;
    [ProtoMember(33)] public int Diggers;
    [ProtoMember(34)] public int Miners;
    [ProtoMember(35)] public List<SleepDig> Digs = new();
    [ProtoMember(36)] public List<SleepDig> Mines = new();
    [ProtoMember(37)] public int Dug;
    [ProtoMember(38)] public int Mined;
    [ProtoMember(39)] public int Builders;
    [ProtoMember(40)] public List<SleepPiece> Pieces = new();
    [ProtoMember(41)] public int Built;
    [ProtoMember(42)] public bool FreeMortar;
    [ProtoMember(43)] public List<SleepPiece> Cellar = new();
    [ProtoMember(44)] public int Potters;
    [ProtoMember(45)] public int Smiths;
    [ProtoMember(46)] public int Tailors;
    [ProtoMember(47)] public bool Beekeeper;
    [ProtoMember(48)] public int Kilns;
    [ProtoMember(49)] public Dictionary<string, string> Fired = new();
    [ProtoMember(50)] public Dictionary<string, int> InKiln = new();
    [ProtoMember(51)] public bool Tiles;
    [ProtoMember(52)] public bool Bricks;
    [ProtoMember(53)] public bool Forge;
    [ProtoMember(54)] public bool AnvilDown;
    [ProtoMember(55)] public bool Lantern;
    [ProtoMember(56)] public bool Quern;
    [ProtoMember(57)] public bool Water;
    [ProtoMember(58)] public string Mould = "";
    [ProtoMember(59)] public Dictionary<string, int> Chunks = new();
    [ProtoMember(60)] public Dictionary<string, int> Users = new();
    [ProtoMember(61)] public List<SleepBarrel> Barrels = new();
    [ProtoMember(62)] public List<string> Coatless = new();
    [ProtoMember(63)] public Dictionary<string, string> Coats = new();
    [ProtoMember(64)] public List<SleepHive> Hives = new();
    [ProtoMember(65)] public int Potted;
    [ProtoMember(66)] public int Smithed;
    [ProtoMember(67)] public int Comb;
    [ProtoMember(68)] public List<SleepPiece> Roads = new();
    [ProtoMember(69)] public int Paved;
    /// <summary>The town's land is being loaded to stake its next building; not before this day.</summary>
    [ProtoMember(70)] public bool Staking;
    [ProtoMember(71)] public int StakeAfter;
    [ProtoMember(72)] public int Scouts;
    [ProtoMember(73)] public int Prospectors;
    /// <summary>The day each is next due out.</summary>
    [ProtoMember(74)] public int NextTrip;
    /// <summary>Born or arrived while the town slept, and not yet given a body.</summary>
    [ProtoMember(75)] public List<string> Joined = new();
    /// <summary>Bed chests of people who left, who took what was in them.</summary>
    [ProtoMember(76)] public List<Data.BlockCoord> LeftChests = new();
    /// <summary>How much longer than their best the town's crops take, poor as its soil is.</summary>
    [ProtoMember(77)] public float Slowness = 1;
    /// <summary>A storehouse with room: nothing is left uncollected for being enough (as awake).</summary>
    [ProtoMember(78)] public bool Storehouse;
    /// <summary>The town is being made to match, and what is left of that.</summary>
    [ProtoMember(20)] public bool Waking;

    /// <summary>No more than a year is lived through at once, however long it has been.</summary>
    public const int MostDays = 400;

    public Ledger Account() => new(Start, Made, Used);

    /// <summary>Lives through each day up to <paramref name="today"/>. Returns how many.</summary>
    public int Advance(int today, Func<int, Ledger, SleepTown, bool>? people = null)
    {
        if (today <= Day) return 0;
        var ledger = Account();
        var town = new SleepTown
        {
            Mouths = Mouths, FoodWanted = FoodWanted, OtherWanted = OtherWanted, Farmers = Farmers, Woodcutters = Woodcutters, Orders = Orders, Plots = Plots, Woodland = Woodland, SeedsPerTree = SeedsPerTree,
            Gatherers = Gatherers, Hunters = Hunters, Helpers = Helpers, Spots = Spots, Traps = Traps, Seed = Seed, TrapCatch = TrapCatch, Bait = Bait,
            Diggers = Diggers, Miners = Miners, Digs = Digs, Mines = Mines,
            Builders = Builders, Pieces = Pieces, FreeMortar = FreeMortar, Slowness = Slowness, Storehouse = Storehouse,
            Cellar = Cellar, Roads = Roads, Potters = Potters, Smiths = Smiths, Tailors = Tailors, Beekeeper = Beekeeper, Kilns = Kilns, Fired = Fired, InKiln = InKiln,
            Tiles = Tiles, Bricks = Bricks, Forge = Forge, AnvilDown = AnvilDown, Lantern = Lantern, Quern = Quern, Water = Water, Mould = Mould,
            Chunks = Chunks, Users = Users, Barrels = Barrels, Coatless = Coatless, Coats = Coats, Hives = Hives,
            FoodDays = code => FoodDays.GetValueOrDefault(code),
            NightLow = d => NightLow.Length == 0 ? 10 : NightLow[d % NightLow.Length],
            Winter = d => Winter.Length > 0 && Winter[d % Winter.Length],
        };
        foreach (var crop in Crops) town.Crops[crop.Type] = crop;
        int lived = 0;
        for (int day = Math.Max(Day + 1, today - MostDays + 1); day <= today; day++, lived++)
        {
            if (people != null && !people(day, ledger, town)) continue;   // nobody left to do the day's work
            var report = SleepDay.Run(ledger, town, day);
            Hungry = report.Hungry;
            Harvested += report.Harvested;
            Felled += report.Felled;
            Picked += report.Picked;
            Meat += report.Meat;
            Dug += report.Dug;
            Mined += report.Mined;
            Built += report.Built;
            Potted += report.Potted;
            Smithed += report.Smithed;
            Comb += report.Comb;
            Paved += report.Paved;
        }
        Day = today;
        Made = ledger.Made;
        Used = ledger.Used;
        return lived;
    }
}
