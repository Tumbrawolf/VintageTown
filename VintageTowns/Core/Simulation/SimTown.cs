using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Simulation;

public enum Work { Farm, Gather, Wood, Dig, Build }
public enum LeaderType { Plain, Steward, Glory, Defender, Greedy }
public enum Good { Forage, Veg, Grain, Logs, Firewood, Earth, Grass, Tools }

/// <summary>Small seeded generator, so a reload or another machine gives the same town.</summary>
public sealed class SimRandom
{
    private ulong s;
    public SimRandom(ulong seed) { s = seed * 0x9E3779B97F4A7C15UL + 0xD1B54A32D192ED03UL; Next(); Next(); }
    private ulong Next() { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return s; }
    public double Value() => (Next() >> 11) * (1.0 / (1UL << 53));
    public bool Chance(double p) => Value() < p;
    public double Range(double a, double b) => a + (b - a) * Value();
    public double Gauss() => Math.Sqrt(-2 * Math.Log(1 - Value())) * Math.Cos(2 * Math.PI * Value());
}

/// <summary>What the land offers a town. Known from climate before the land is generated.</summary>
public record SimSite(double MeanTemp, double Forage, double Forest, double Soil, bool Water, int MaxPlots)
{
    public const double Swing = 13;
    /// <summary>Expected temperature. Day 0 is the start of spring.</summary>
    public double Normal(int day, int year) => MeanTemp + Swing * Math.Sin(2 * Math.PI * (day % year) / year);
    public bool Grows(int day, int year) => Normal(day, year) > 5;

    public static SimSite Random(SimRandom r) => new(
        r.Range(3, 14), r.Range(0.6, 1.4), r.Range(0.6, 1.4), r.Range(0.45, 0.85), r.Chance(0.75), (int)r.Range(90, 300));
}

public sealed class SimPerson
{
    public int Id; public bool Male; public int Born, DiesOn = int.MaxValue; public int Mother = -1, Father = -1; public int Partner = -1;
    public Work Job; public double[] Practice = new double[5];
    public double Short;             // days short of food (PLANNER.md section 5)
    public double Morale = 0.7; public int ColdNights; public bool Founder;
    public double HoursLeft;         // today
    public int Craft;                // metal step this person knows: 0 stone, 1 copper, 2 bronze, 3 iron, 4 steel and machines
    public double Mood = 50, Nature, Steady = 1, Grief;   // Grief: fading memories, negative is sad
    public LeaderType Style; public double Likeable;
    public int AwayUntil = -1;       // travelling with a caravan
}

public sealed class SimHut { public int A, B; }

public sealed class SimCrop { public double Plots; public bool Grain; public double Growth; }

public sealed class SimProject
{
    public string Kind = ""; public double Earth, Grass, Logs, Firewood, Labour; public int CoupleA = -1, CoupleB = -1;
    public double DoneLabour; public int Started;
}

/// <summary>Stock with a running account, so nothing can appear or vanish unnoticed.</summary>
public sealed class SimLedger
{
    private readonly double[] stock = new double[8], made = new double[8], used = new double[8];
    public double this[Good g] => stock[(int)g];
    public void Add(Good g, double n) { if (n <= 0) return; stock[(int)g] += n; made[(int)g] += n; }
    public double Take(Good g, double n) { n = Math.Clamp(n, 0, stock[(int)g]); stock[(int)g] -= n; used[(int)g] += n; return n; }
    public double Imbalance() => Enumerable.Range(0, 8).Max(i => Math.Abs(made[i] - used[i] - stock[i]) / Math.Max(1, made[i]));
}

public sealed class SimTown
{
    public string Name = ""; public SimSite Site = null!; public SimRandom Rng = null!;
    public int Day; public int NextId; public bool Fallen; public int FallenDay; public string Cause = "";
    public List<SimPerson> People = new(); public SimLedger Goods = new();
    public List<SimHut> Huts = new(); public int Shelters, Longhouses;
    public double Plots; public List<SimCrop> Crops = new(); public double Fertility = 1;
    public double GameStock = 1, MeatTaken;
    public double ForageStock = 1; public bool HasWell, HasPot;
    public SimProject? Project; public double YearTemp, YearYield = 1;
    public int LastHungryDay = -999, LastDeathDay = -999, LastLeftDay = -999; public int HungerDeaths, DangerDeaths, AgeDeaths, Left, Births, Joined, Exodus;
    public double CampDistance = -1, CampStrength, CampFood; public int HungryRaids; public int[] RaidsBySeason = new int[4]; public int LastRaidDay = -999, NextStorm; public double Repairs;
    public int RaidsSeen, RaidsBeaten, BrutalRaids, FellToRaid, Taken, Returned, RaidDeaths; public List<(SimPerson who, int until)> Captives = new();
    public bool[] Ore = new bool[4]; public int Best, Books, Setbacks, Recovered; public double Progress; public int[] FirstAt = { 0, -1, -1, -1, -1 };
    public double MoodSum, LowDays, MoodDays, Skipped; public int FeastsHeld, LastFeast = -999, MoodDeaths, MoodRaids, MoodBirths, MoodLong;
    public SimPerson? Leader; public double Support; public int LedSince, LastMonument = -999, Monuments, Ousted, Gatherings; public double Skimmed;
    public int[] DaysLed = new int[5]; public int FellUnder = -1;
    public SimTown? Overlord; public int Cap = int.MaxValue; public bool Cultish; public double Fear, Blight; public int CultDays, CultFrom = -1, CultsEnded; public int[] CultBy = new int[3];
    /// <summary>-1 to 1: peaceful to militant, self-sufficient to mercantile, insular to welcoming, practical to devout.</summary>
    public double[] Trait = new double[4], Nature = new double[4]; public int SeenDeaths, SeenRaids, SeenTrips, SeenJoined, SeenHunger;
    /// <summary>0 camp (to 5 people), 1 hamlet (to 10), 2 village (to 18), 3 town.</summary>
    public static int StageOf(int people) => people <= 5 ? 0 : people <= 10 ? 1 : people <= 18 ? 2 : 3;
    public static readonly int[] StageMost = { 5, 10, 18, int.MaxValue };
    public int KnownFor;             // 0 grain, 1 wood, 2 pottery, 3 stone
    public double X, Z, Gears = 40; public int TripsOut, TripsLost; public SimCaravan? Exposed;
    public int Peak; public int LastJobReview = -999;
    public List<(int day, string text)> History = new();

    public bool IsAdult(SimPerson p, SimConfig c) => Day - p.Born >= c.ChildYears * c.DaysPerYear;
    public bool IsHelper(SimPerson p, SimConfig c) => !IsAdult(p, c) && Day - p.Born >= c.ChildYears * c.DaysPerYear / 2;
    public int Beds => Shelters * 2 + Longhouses * 8;
    public int LonghousePeople => People.Count - People.Count(p => Huts.Any(h => LivesIn(p, h)));
    public bool LivesIn(SimPerson p, SimHut h) => p.Id == h.A || p.Id == h.B || (childOf(p, h) && Day - p.Born < ChildDays);
    public int ChildDays;
    private static bool childOf(SimPerson p, SimHut h) => p.Mother >= 0 && (p.Mother == h.A || p.Mother == h.B);
    public void Note(string t) => History.Add((Day, t));
    public string When(int day, int year) => $"Year {day / year + 1} {new[] { "spring", "summer", "autumn", "winter" }[day % year * 4 / year]}";
}
