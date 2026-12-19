using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;
using VintageTowns.Core.Simulation;

int towns = args.Length > 0 ? int.Parse(args[0]) : 1000;
const int Years = 20;

(List<SimTown> all, int[][] pop) Run(SimConfig c, int n, ulong seed0 = 1)
{
    var all = new SimTown[n]; var pop = new int[n][];
    Parallel.For(0, n, i =>
    {
        var t = TownSimulation.Found($"Town {i + 1}", seed0 + (ulong)i, c);
        pop[i] = new int[Years + 1]; pop[i][0] = t.People.Count;
        for (int d = 0; d < Years * c.DaysPerYear; d++)
        {
            TownSimulation.RunDay(t, c);
            if (t.People.Count > c.MaxPeople) throw new Exception("over the cap");
            if ((d + 1) % c.DaysPerYear == 0) pop[i][(d + 1) / c.DaysPerYear] = t.Fallen ? 0 : t.People.Count;
        }
        if (t.Goods.Imbalance() > 1e-6) throw new Exception($"goods don't balance in {t.Name}: {t.Goods.Imbalance()}");
        all[i] = t;
    });
    return (all.ToList(), pop);
}

void Row(string name, SimConfig c)
{
    var (all, pop) = Run(c, towns);
    double Alive(int y) => 100.0 * pop.Count(p => p[y] > 0) / towns;
    var end = all.Where(t => !t.Fallen).Select(t => t.People.Count).Order().ToList();
    int Q(double q) => end.Count == 0 ? 0 : end[(int)(q * (end.Count - 1))];
    double ty = all.Sum(t => (t.Fallen ? t.FallenDay : t.Day) / (double)c.DaysPerYear);
    Console.WriteLine($"{name,-34} {Alive(1),5:0}% {Alive(3),5:0}% {Alive(10),5:0}% {Alive(20),5:0}%   {Q(.1),3}/{Q(.5),2}/{Q(.9),2}   {all.Count(t => t.Fallen && t.Cause == "hunger"),5} {all.Count(t => t.Fallen && t.Cause == "danger"),5}   {all.Sum(t => t.HungerDeaths) / ty,6:0.00} {all.Sum(t => t.Left) / ty,6:0.00} {all.Sum(t => t.Births) / ty,6:0.00}");
}

var basic = new SimConfig();
var sw = Stopwatch.StartNew(); var a = Run(basic, towns); sw.Stop();
var b = Run(basic, Math.Min(50, towns));
for (int i = 0; i < b.all.Count; i++) if (!a.pop[i].SequenceEqual(b.pop[i])) throw new Exception("same seed gave a different town");
Console.WriteLine($"checks passed: goods balance, cap held, same seed same town. {towns} towns x {Years} years in {sw.Elapsed.TotalSeconds:0.0}s\n");

if (!args.Contains("century") && !args.Contains("raids") && !args.Contains("trade") && !args.Contains("tech") && !args.Contains("leaders") && !args.Contains("war") && !args.Contains("character") && !args.Contains("morale") && !args.Contains("hunting") && !args.Contains("graves")) {
Console.WriteLine($"{"",-34} alive after year            people      fell from       per town-year");
Console.WriteLine($"{"",-34}     1      3     10     20   10/50/90   hunger danger  starve   left births");
Row("as in the docs", basic);
Row("+ looks ahead to the next harvest", basic with { LookAheadToHarvest = true });
Row("+ knows what its land can feed", basic with { KnowsItsLimit = true });
Row("+ households leave 5 days apart", basic with { DaysBetweenLeaving = 5 });
Row("+ rationing in winter", basic with { Rationing = true });
}
var best = basic with { LookAheadToHarvest = true, KnowsItsLimit = true, DaysBetweenLeaving = 5, Rationing = true };
if (!args.Contains("century") && !args.Contains("raids") && !args.Contains("trade") && !args.Contains("tech") && !args.Contains("leaders") && !args.Contains("war") && !args.Contains("character") && !args.Contains("morale") && !args.Contains("hunting") && !args.Contains("graves")) Row("all four", best);
if (args.Contains("all"))
{
    Console.WriteLine("\nAll four rules, changing one other thing at a time:");
    Row("start with 3 people", best with { StartPeople = 3 });
    Row("start with 8 people", best with { StartPeople = 8 });
    Row("no families", best with { Families = false });
    Row("no newcomers", best with { NewcomersPerYear = 0 });
    Row("neither", best with { Families = false, NewcomersPerYear = 0 });
    Row("child grows in 1 year", best with { ChildYears = 1 });
    Row("child grows in 4 years", best with { ChildYears = 4 });
    Row("no danger", best with { DangerDeathsPerPersonYear = 0 });
    Row("danger x3", best with { DangerDeathsPerPersonYear = 0.09 });
    Row("people eat 30% more", best with { NeedPerDay = basic.NeedPerDay * 1.3 });
    Row("people eat 30% less", best with { NeedPerDay = basic.NeedPerDay * 0.7 });
    Row("half the farmland", best with { LandScale = 0.5 });
    Row("three times the farmland", best with { LandScale = 3 });
    Row("docs rules, three times the land", basic with { LandScale = 3 });
    Row("foraging half as good", best with { ForagePerHour = basic.ForagePerHour / 2 });
    Row("starting food 30 days", best with { StartFoodDays = 30 });
    Row("no starting field", best with { StartPlots = 0 });
    Row("spare-food margin 1.0", best with { LimitMargin = 1.0 });
    Row("spare-food margin 1.6", best with { LimitMargin = 1.6 });
}
if (args.Contains("raids"))
{
    Console.WriteLine($"\n{towns} towns, 20 years: alive 10/20, middle size, raids per town-year, beaten, taken, returned, killed by raids and storms per town-year");
    var r0 = SimConfig.Recommended; var r1 = r0 with { Raids = true, DangerDeathsPerPersonYear = 0.02 };
    foreach (var (name, c) in new[] { ("no raids or storms", r0), ("camps don't raid from hunger", r1 with { HungryCamps = false }), ("raids and storms", r1), ("camps forage better", r1 with { CampForage = 2.2 }),
        ("camps forage worse", r1 with { CampForage = 1.3 }), ("camps store 25 days", r1 with { CampStoreDays = 25 }), ("cautious towns", r1 with { LimitMargin = 1 }) })
    {
        var (all, pop) = Run(c, towns); double ty = all.Sum(t => (t.Fallen ? t.FallenDay : t.Day) / 108.0);
        var end = all.Where(t => !t.Fallen).Select(t => t.People.Count).Order().ToList();
        Console.WriteLine($"{name,-28} {100.0 * pop.Count(x => x[10] > 0) / towns,3:0}% {100.0 * pop.Count(x => x[20] > 0) / towns,3:0}%  {end[end.Count / 2],3}   {all.Sum(t => t.RaidsSeen) / ty,5:0.00} {100.0 * all.Sum(t => t.RaidsBeaten) / Math.Max(1, all.Sum(t => t.RaidsSeen)),4:0}%  {all.Sum(t => t.Taken),5} {all.Sum(t => t.Returned),5}  {all.Sum(t => t.RaidDeaths) / ty,5:0.000}  brutal {100.0 * all.Sum(t => t.BrutalRaids) / Math.Max(1, all.Sum(t => t.RaidsSeen)),3:0}%  ended by a raid {all.Sum(t => t.FellToRaid)}, from hunger {100.0 * all.Sum(t => t.HungryRaids) / Math.Max(1, all.Sum(t => t.RaidsSeen)):0}%, spring/summer/autumn/winter {string.Join("/", Enumerable.Range(0, 4).Select(k => (100.0 * all.Sum(t => t.RaidsBySeason[k]) / Math.Max(1, all.Sum(t => t.RaidsSeen))).ToString("0")))}, camp size {all.Where(t => t.CampDistance >= 0).Select(t => t.CampStrength).DefaultIfEmpty().Average():0.0}");
        if (name == "raids and storms")
            foreach (var g in all.GroupBy(t => t.CampDistance < 0 ? "no camp" : t.CampDistance < 1500 ? "camp within 1,500" : t.CampDistance < 3000 ? "camp 1,500-3,000" : "camp beyond 3,000").OrderBy(g => g.Key))
                Console.WriteLine($"      {g.Key,-20} {g.Count(),4} towns, {g.Sum(t => t.RaidsSeen) / g.Sum(t => (t.Fallen ? t.FallenDay : t.Day) / 108.0):0.00} raids a year, {100.0 * g.Count(t => !t.Fallen) / g.Count():0}% alive");
    }
    return;
}
if (args.Contains("trade"))
{
    int regions = towns / 16;
    var b0 = SimConfig.Recommended with { Raids = true, DangerDeathsPerPersonYear = 0.02 };
    Console.WriteLine($"\n{regions} regions of 16 towns, 20 years");
    foreach (var (name, c) in new[] { ("no trade", b0), ("spare food only", b0 with { Trade = true }), ("+ wares every 20 days", b0 with { Trade = true, GoodsRunDays = 20 }), ("  no ambushes", b0 with { Trade = true, GoodsRunDays = 20, Ambushes = false }),
        ("  no caravan guards", b0 with { Trade = true, GoodsRunDays = 20, CaravanGuards = false }), ("+ wares every 10 days", b0 with { Trade = true, GoodsRunDays = 10 }), ("+ wares every 40 days", b0 with { Trade = true, GoodsRunDays = 40 }) })
    {
        var r = new SimRegion[regions];
        Parallel.For(0, regions, k => { r[k] = new SimRegion((ulong)k + 1, c, 16, 12000); for (int d = 0; d < 20 * c.DaysPerYear; d++) r[k].RunDay(); foreach (var t in r[k].Towns) if (t.Goods.Imbalance() > 1e-6) throw new Exception("goods don't balance"); });
        var all = r.SelectMany(x => x.Towns).ToList(); double ty = all.Sum(t => (t.Fallen ? t.FallenDay : t.Day) / 108.0);
        int trips = Math.Max(1, r.Sum(x => x.Trips));
        Console.WriteLine($"{name,-28} alive {100.0 * all.Count(t => !t.Fallen) / all.Count,3:0}%  size {all.Where(t => !t.Fallen).Select(t => t.People.Count).Order().ElementAt(all.Count(t => !t.Fallen) / 2)}  starved+left/yr {all.Sum(t => t.HungerDeaths + t.Left) / ty:0.00}  town raids/yr {all.Sum(t => t.RaidsSeen) / ty:0.00}  trips/yr {r.Sum(x => x.Trips) / ty:0.00}  robbed {100.0 * r.Sum(x => x.Robbed) / trips:0}%  guarded {100.0 * r.Sum(x => x.Guarded) / trips:0}%  by cart {100.0 * r.Sum(x => x.CartTrips) / trips:0}%  load {r.Sum(x => x.FoodMoved) / trips / c.NeedPerDay:0}  formed roads/region {r.Average(x => x.Roads.Values.Count(w => w >= 0.5)):0.0}  known links {r.Average(x => x.Known.Count):0}");
    }
    return;
}
if (args.Contains("tech"))
{
    int regions = towns / 16;
    var b0 = SimConfig.Recommended with { Raids = true, DangerDeathsPerPersonYear = 0.02, Trade = true, GoodsRunDays = 20, Tech = true };
    Console.WriteLine($"\n{regions} regions of 16 towns. Share of living towns at stone/copper/bronze/iron/steel");
    foreach (var (name, c) in new[] { ("as decided", b0), ("no ore by trade", b0 with { OreByTrade = false }), ("no books", b0 with { Books = false }), ("no books or apprentices", b0 with { Books = false, Apprentices = false }),
        ("ore scarcer by a third", b0 with { OreChance = new[] { 0.3, 0.17, 0.27, 0.27 } }), ("steps twice as slow", b0 with { StepYears = new[] { 1.4, 2.0, 2.6, 6 } }) })
    {
        var r = new SimRegion[regions]; var at = new int[3, 5];
        Parallel.For(0, regions, k =>
        {
            r[k] = new SimRegion((ulong)k + 1, c, 16, 12000);
            for (int d = 1; d <= 20 * c.DaysPerYear; d++)
            {
                r[k].RunDay();
                int q = d == 3 * c.DaysPerYear ? 0 : d == 8 * c.DaysPerYear ? 1 : d == 20 * c.DaysPerYear ? 2 : -1;
                if (q >= 0) foreach (var t in r[k].Towns.Where(t => !t.Fallen)) System.Threading.Interlocked.Increment(ref at[q, t.Best]);
            }
        });
        var all = r.SelectMany(x => x.Towns).ToList();
        string Mix(int q) { double n = Enumerable.Range(0, 5).Sum(k => at[q, k]); return string.Join("/", Enumerable.Range(0, 5).Select(k => (100 * at[q, k] / n).ToString("0"))); }
        var iron = all.Where(t => t.FirstAt[3] >= 0).Select(t => t.FirstAt[3] / 108.0).Order().ToList();
        Console.WriteLine($"{name,-26} 3y {Mix(0),-14} 8y {Mix(1),-16} 20y {Mix(2),-16} alive {100.0 * all.Count(t => !t.Fallen) / all.Count:0}%  reached iron {100.0 * iron.Count / all.Count:0}%: fastest {iron.FirstOrDefault():0.0}, 1 in 10 by {(iron.Count > 0 ? iron[iron.Count / 10] : 0):0.0}, half by {(iron.Count > 0 ? iron[iron.Count / 2] : 0):0.0} y  craft lost {all.Sum(t => t.Setbacks)} regained {all.Sum(t => t.Recovered)}");
    }
    return;
}
if (args.Contains("leaders"))
{
    int regions = towns / 16;
    var b0 = SimConfig.Recommended with { Raids = true, DangerDeathsPerPersonYear = 0.02, Trade = true, GoodsRunDays = 20, Leaders = true };
    Console.WriteLine($"\n{regions} regions of 16 towns, 20 years");
    foreach (var (name, c) in new[] { ("no leaders", b0 with { Leaders = false }), ("town picks, can replace", b0), ("town picks, for life", b0 with { CanReplaceLeaders = false }),
        ("always plain", b0 with { OnlyLeader = 0 }), ("always steward", b0 with { OnlyLeader = 1 }), ("always glory seeker", b0 with { OnlyLeader = 2 }), ("always defender", b0 with { OnlyLeader = 3 }), ("always greedy", b0 with { OnlyLeader = 4 }) })
    {
        var r = new SimRegion[regions];
        Parallel.For(0, regions, k => { r[k] = new SimRegion((ulong)k + 1, c, 16, 12000); for (int d = 0; d < 20 * c.DaysPerYear; d++) r[k].RunDay(); });
        var all = r.SelectMany(x => x.Towns).ToList(); double ty = all.Sum(t => (t.Fallen ? t.FallenDay : t.Day) / 108.0);
        Console.WriteLine($"{name,-26} alive {100.0 * all.Count(t => !t.Fallen) / all.Count,3:0}%  size {all.Where(t => !t.Fallen).Select(t => t.People.Count).Order().ElementAt(all.Count(t => !t.Fallen) / 2),2}  starved+left/yr {all.Sum(t => t.HungerDeaths + t.Left) / ty:0.00}  raids beaten {100.0 * all.Sum(t => t.RaidsBeaten) / Math.Max(1, all.Sum(t => t.RaidsSeen)):0}%  monuments/town {all.Average(t => t.Monuments):0.0}  voted out/town {all.Average(t => t.Ousted):0.0}");
        if (name == "town picks, can replace")
        {
            double days = all.Sum(t => t.DaysLed.Sum());
            for (int s = 0; s < 5; s++) Console.WriteLine($"      {(LeaderType)s,-9} leads {100 * all.Sum(t => t.DaysLed[s]) / days,3:0}% of the time, {all.Count(t => t.Fallen && t.FellUnder == s)} towns fell under one ({1000.0 * all.Count(t => t.Fallen && t.FellUnder == s) / (all.Sum(t => t.DaysLed[s]) / 108.0):0.0} per 1,000 years led)");
        }
    }
    return;
}
if (args.Contains("war"))
{
    int regions = towns / 16;
    var b0 = SimConfig.Recommended with { Raids = true, DangerDeathsPerPersonYear = 0.02, Trade = true, GoodsRunDays = 20, Leaders = true, Wars = true };
    Console.WriteLine($"\n{regions} regions of 16 towns, 20 years");
    foreach (var (name, c) in new[] { ("no war", b0 with { Wars = false }), ("tension 0.7", b0 with { TensionRate = 0.7 }), ("tension 0.5", b0 with { TensionRate = 0.5 }), ("as decided", b0), ("tension 0.3", b0 with { TensionRate = 0.3 }), ("no wares trade, 0.4", b0 with { GoodsRunDays = 0, TensionRate = 0.4 }), ("no allies, 0.4", b0 with { AlliesHelp = false, TensionRate = 0.4 }) })
    {
        var r = new SimRegion[regions];
        Parallel.For(0, regions, k => { r[k] = new SimRegion((ulong)k + 1, c, 16, 12000); for (int d = 0; d < 20 * c.DaysPerYear; d++) r[k].RunDay(); foreach (var t in r[k].Towns) if (t.Goods.Imbalance() > 1e-6) throw new Exception("goods don't balance"); });
        var all = r.SelectMany(x => x.Towns).ToList(); double w = Math.Max(1, r.Sum(x => x.Fought));
        Console.WriteLine($"{name,-22} alive {100.0 * all.Count(t => !t.Fallen) / all.Count,3:0}%  one war per region every {(r.Sum(x => x.Fought) == 0 ? 0 : regions * 20 / w):0.0} y  regions with none {100.0 * r.Count(x => x.Fought == 0) / regions:0}%  ends: even {100 * r.Sum(x => x.Treaties) / w:0}% tribute+land {100 * r.Sum(x => x.Tributes) / w:0}% annexed {100 * r.Sum(x => x.Annexed) / w:0}% emptied {100 * r.Sum(x => x.Emptied) / w:0}% burned {100 * r.Sum(x => x.Burned) / w:0}%  dead/war {r.Sum(x => x.WarDead) / w:0.0}  taken {r.Sum(x => x.Taken)}  freed {r.Sum(x => x.Freed)} of {r.Sum(x => x.Annexed)}");
    }
    return;
}
if (args.Contains("character"))
{
    int regions = towns / 16;
    var b0 = SimConfig.Recommended with { Raids = true, DangerDeathsPerPersonYear = 0.02, Trade = true, GoodsRunDays = 20, Leaders = true, Wars = true, Character = true };
    Console.WriteLine($"\n{regions} regions of 16 towns, 20 years");
    foreach (var (name, c) in new[] { ("off", b0 with { Character = false }), ("fade .007 preach .02", b0 with { FearFades = 0.007, PreachersPerYear = 0.02 }), ("fade .008 preach .015", b0 with { FearFades = 0.008, PreachersPerYear = 0.015 }), ("fade .010 preach .015", b0 with { FearFades = 0.010, PreachersPerYear = 0.015 }) })
    {
        var r = new SimRegion[regions];
        Parallel.For(0, regions, k => { r[k] = new SimRegion((ulong)k + 1, c, 16, 12000); for (int d = 0; d < 20 * c.DaysPerYear; d++) r[k].RunDay(); });
        var all = r.SelectMany(x => x.Towns).ToList(); var live = all.Where(t => !t.Fallen).ToList(); var ever = all.Where(t => t.CultBy.Sum() > 0).ToList();
        string Tr(int k) => $"{100.0 * live.Count(t => t.Trait[k] < -0.33) / live.Count:0}/{100.0 * live.Count(t => Math.Abs(t.Trait[k]) <= 0.33) / live.Count:0}/{100.0 * live.Count(t => t.Trait[k] > 0.33) / live.Count:0}";
        Console.WriteLine($"{name,-20} alive {100.0 * live.Count / all.Count,3:0}%  cultish now {100.0 * live.Count(t => t.Cultish) / live.Count:0.0}%  ever {100.0 * ever.Count / all.Count:0}% (start {all.Sum(t => t.CultBy[0])}, fear {all.Sum(t => t.CultBy[1])}, preacher {all.Sum(t => t.CultBy[2])})  ended {all.Sum(t => t.CultsEnded)}, lasting {(ever.Count == 0 ? 0 : all.Sum(t => t.CultDays) / 108.0 / all.Sum(t => t.CultBy.Sum())):0.0} y  ever-cultish alive {(ever.Count == 0 ? 0 : 100.0 * ever.Count(t => !t.Fallen) / ever.Count):0}%   peaceful/-/militant {Tr(0)}  self/-/mercantile {Tr(1)}  insular/-/welcoming {Tr(2)}  practical/-/devout {Tr(3)}");
    }
    return;
}
if (args.Contains("morale"))
{
    int regions = towns / 16;
    var b0 = SimConfig.Recommended with { Raids = true, DangerDeathsPerPersonYear = 0.02, Trade = true, GoodsRunDays = 20, Leaders = true, Wars = true, Character = true };
    Console.WriteLine($"\n{regions} regions of 16 towns, 20 years");
    foreach (var (name, c) in new[] { ("old simple morale", b0), ("moods", b0 with { Moods = true }), ("moods, no feasts", b0 with { Moods = true, Feasts = false }), ("moods, no rallying", b0 with { Moods = true, RallyInEmergency = false }) })
    {
        var r = new SimRegion[regions];
        Parallel.For(0, regions, k => { r[k] = new SimRegion((ulong)k + 1, c, 16, 12000); for (int d = 0; d < 20 * c.DaysPerYear; d++) r[k].RunDay(); });
        var all = r.SelectMany(x => x.Towns).ToList(); var live = all.Where(t => !t.Fallen).ToList(); double ty = all.Sum(t => (t.Fallen ? t.FallenDay : t.Day) / 108.0);
        double md = Math.Max(1, all.Sum(t => t.MoodDays));
        var moods = live.SelectMany(t => t.People).Select(p => p.Mood).Order().ToList();
        string Share(double lo, double hi) => $"{100.0 * moods.Count(m => m >= lo && m < hi) / moods.Count:0}%";
        Console.WriteLine($"{name,-22} alive {100.0 * live.Count / all.Count:0}%  starved+left/yr {all.Sum(t => t.HungerDeaths + t.Left) / ty:0.00}  average mood {all.Sum(t => t.MoodSum) / md:0}  low or worse {100 * all.Sum(t => t.LowDays) / md:0.0}% of days  skipped days per person a year {108 * all.Sum(t => t.Skipped) / md:0.0}  feasts a year {all.Sum(t => t.FeastsHeld) / ty:0.0}  now: miserable {Share(0, 20)} low {Share(20, 35)} steady {Share(35, 65)} cheerful {Share(65, 80)} joyful {Share(80, 101)}");
    }
    return;
}
if (args.Contains("hunting"))
{
    var b0 = SimConfig.Recommended with { Raids = true, DangerDeathsPerPersonYear = 0.02, Moods = true };
    Console.WriteLine($"\n{towns} towns on their own, no trade: alive after 1/3/20 years");
    foreach (var (name, c) in new[] { ("no hunting", b0), ("hunters hold back", b0 with { Hunting = true }), ("hunters don't hold back", b0 with { Hunting = true, LeaveGame = 0 }), ("twice the game", b0 with { Hunting = true, GameLand = 120000 }) })
    {
        var (all, pop) = Run(c, towns); double ty = all.Sum(t => (t.Fallen ? t.FallenDay : t.Day) / 108.0), eaten = all.Sum(t => t.MeatTaken) / ty;
        string A(int y) => $"{100.0 * pop.Count(x => x[y] > 0) / towns:0}%";
        Console.WriteLine($"{name,-26} {A(1)} {A(3)} {A(20)}  size {all.Where(t => !t.Fallen).Select(t => t.People.Count).Order().ElementAt(all.Count(t => !t.Fallen) / 2)}  starved+left/yr {all.Sum(t => t.HungerDeaths + t.Left) / ty:0.00}  meat a year {eaten / c.NeedPerDay:0} person-days  game left {100 * all.Where(t => !t.Fallen).Average(t => t.GameStock):0}%");
    }
    return;
}
if (args.Contains("graves"))
{
    int regions = towns / 16;
    var c = SimConfig.Recommended with { Raids = true, DangerDeathsPerPersonYear = 0.02, Trade = true, GoodsRunDays = 20, Leaders = true, Wars = true, Character = true, Moods = true, Hunting = true };
    foreach (int years in new[] { 5, 20, 50 })
    {
        var r = new SimRegion[regions];
        Parallel.For(0, regions, k => { r[k] = new SimRegion((ulong)k + 1, c, 16, 12000); for (int d = 0; d < years * c.DaysPerYear; d++) r[k].RunDay(); });
        var all = r.SelectMany(x => x.Towns).ToList();
        int Dead(SimTown t) => t.HungerDeaths + t.DangerDeaths + t.AgeDeaths;
        var live = all.Where(t => !t.Fallen).Select(Dead).Order().ToList();
        double n = Math.Max(1, all.Sum(Dead));
        Console.WriteLine($"{years} years: alive {100.0 * live.Count / all.Count:0}%, graves per living town {live[live.Count / 10]}/{live[live.Count / 2]}/{live[live.Count * 9 / 10]} (low/middle/high), causes: violence and accident {100 * all.Sum(t => t.DangerDeaths) / n:0}%, hunger {100 * all.Sum(t => t.HungerDeaths) / n:0}%, age {100 * all.Sum(t => t.AgeDeaths) / n:0}%");
    }
    return;
}
if (args.Contains("century"))
{
    Console.WriteLine($"\n100 years, {towns} towns: alive after 20/50/100, middle size at 20/50/100, causes hunger/danger/age, old-age deaths per town-century, % who die of age");
    foreach (var (name, c) in new[] {
        ("no old age", SimConfig.Recommended with { LifeMax = 0 }),
        ("lifespan 20-100, even", SimConfig.Recommended with { LifeSkew = 1 }),
        ("lifespan 20-100, mostly short", SimConfig.Recommended),
        ("mostly short, no newcomers", SimConfig.Recommended with { NewcomersPerYear = 0 }),
        ("mostly short, margin 1.0", SimConfig.Recommended with { LimitMargin = 1 }) })
    {
        var r = new SimTown[towns]; var at = new int[towns, 3];
        Parallel.For(0, towns, i =>
        {
            var t = r[i] = TownSimulation.Found("t", 500_000 + (ulong)i, c);
            for (int d = 1; d <= 100 * c.DaysPerYear; d++)
            {
                TownSimulation.RunDay(t, c);
                int k = d == 20 * c.DaysPerYear ? 0 : d == 50 * c.DaysPerYear ? 1 : d == 100 * c.DaysPerYear ? 2 : -1;
                if (k >= 0) at[i, k] = t.Fallen ? 0 : t.People.Count;
            }
            if (t.Goods.Imbalance() > 1e-6) throw new Exception("goods don't balance");
        });
        string A(int k) => $"{100.0 * Enumerable.Range(0, towns).Count(i => at[i, k] > 0) / towns:0}%";
        int M(int k) { var l = Enumerable.Range(0, towns).Select(i => at[i, k]).Where(n => n > 0).Order().ToList(); return l.Count == 0 ? 0 : l[l.Count / 2]; }
        double ty = r.Sum(t => (t.Fallen ? t.FallenDay : t.Day) / 108.0);
        double ends = r.Sum(t => t.AgeDeaths + t.HungerDeaths + t.DangerDeaths + t.Left);
        Console.WriteLine($"{name,-32} {A(0),4} {A(1),4} {A(2),4}   {M(0),2} {M(1),2} {M(2),2}   {r.Count(t => t.Cause == "hunger"),4} {r.Count(t => t.Cause == "danger"),4} {r.Count(t => t.Cause == "age"),4}   {100 * r.Sum(t => t.AgeDeaths) / ty,5:0.0}  {100 * r.Sum(t => t.AgeDeaths) / ends:0}%");
    }
    return;
}
if (args.Contains("recheck"))
{
    Console.WriteLine("\nRecommended settings on three fresh sets of towns:");
    foreach (ulong s in new ulong[] { 100_001, 200_001, 300_001 })
    {
        var (_, p) = Run(SimConfig.Recommended, towns, s);
        Console.WriteLine($"  alive after 10 years {100.0 * p.Count(x => x[10] > 0) / towns:0}%, after 20 years {100.0 * p.Count(x => x[20] > 0) / towns:0}%");
    }
    foreach (var m in new[] { 0.7, 0.8, 0.9, 1.0, 1.25 }) Row($"spare-food margin {m}", SimConfig.Recommended with { LimitMargin = m });
}
if (args.Contains("leaving"))
{
    Console.WriteLine("\nHow people leave (recommended settings otherwise):");
    foreach (var (gap, at, ch) in new[] { (0, 7.0, .06), (5, 7.0, .06), (2, 7.0, .06), (1, 7.0, .06), (2, 5.0, .10), (2, 5.0, .20), (1, 5.0, .10), (3, 4.0, .20) })
        Row($"gap {gap}d, from day {at:0}, chance {ch:0%}", SimConfig.Recommended with { DaysBetweenLeaving = gap, LeaveAt = at, LeaveChancePerDay = ch });
}
if (args.Contains("tune"))
{
    var land = basic with { LandScale = 3 };
    Console.WriteLine("\nIs the limit rule still what matters with three times the farmland?");
    Row("docs rules", land);
    Row("only the limit rule", land with { KnowsItsLimit = true });
    Row("the other three, no limit rule", best with { LandScale = 3, KnowsItsLimit = false });
    Console.WriteLine("\nLooking for rise and fall (all four rules, three times the farmland):");
    var b3 = best with { LandScale = 3 };
    Row("as is", b3);
    Row("margin 1.0", b3 with { LimitMargin = 1.0 });
    Row("margin 0.8, optimistic towns", b3 with { LimitMargin = 0.8 });
    Row("harvests vary twice as much", b3 with { HarvestSwing = 0.36 });
    Row("varying harvests + margin 0.8", b3 with { HarvestSwing = 0.36, LimitMargin = 0.8 });
    Row("danger x2", b3 with { DangerDeathsPerPersonYear = 0.06 });
    Row("varying, margin 0.8, danger x2", b3 with { HarvestSwing = 0.36, LimitMargin = 0.8, DangerDeathsPerPersonYear = 0.06 });
}
if (args.Contains("stories"))
{
    var (all, pop) = Run(SimConfig.Recommended, towns);
    var pick = new[] { all.Where(t => !t.Fallen).MaxBy(t => t.People.Count), all.FirstOrDefault(t => t.Fallen && t.Cause == "hunger"), all.FirstOrDefault(t => t.Fallen && t.Cause == "danger"), all.Where(t => !t.Fallen).MaxBy(t => t.Peak - t.People.Count) };
    foreach (var t in pick.OfType<SimTown>())
    {
        Console.WriteLine($"\n{t.Name}: mean {t.Site.MeanTemp:0.0} C, soil {t.Site.Soil:0.00}, farmland {t.Site.MaxPlots}, water {t.Site.Water}, peak {t.Peak}, now {(t.Fallen ? "fallen" : t.People.Count)}");
        foreach (var (d, s) in t.History) Console.WriteLine($"  {t.When(d, basic.DaysPerYear)}: {s}");
    }
    Console.WriteLine("\nsurvival by climate (mean temperature, farmland):");
    foreach (var g in all.GroupBy(t => ((int)(t.Site.MeanTemp - 3) / 3, t.Site.MaxPlots / 100)).OrderBy(g => g.Key))
        Console.WriteLine($"  {3 + g.Key.Item1 * 3}-{6 + g.Key.Item1 * 3} C, {g.Key.Item2 * 100}+ plots: {100.0 * g.Count(t => !t.Fallen) / g.Count():0}% of {g.Count()}, median {g.Where(t => !t.Fallen).Select(t => t.People.Count).Order().DefaultIfEmpty().ElementAt(g.Count(t => !t.Fallen) / 2)} people");
}
