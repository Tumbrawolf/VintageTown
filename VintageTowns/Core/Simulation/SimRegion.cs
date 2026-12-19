using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Simulation;

public sealed class SimCaravan
{
    public SimTown From = null!, To = null!; public List<SimPerson> Crew = new(); public int Guards;
    public double Food, Paid, Wares; public int Arrives; public bool Cart, Robbed;
}

public sealed class SimWar { public int A, B, Start; public double Score; }

/// <summary>Neighbouring towns living side by side and trading food (docs/TRADE.md).</summary>
public sealed class SimRegion
{
    public List<SimTown> Towns = new(); public List<SimCaravan> OnTheRoad = new();
    public HashSet<(int, int)> Known = new(); public Dictionary<(int, int), double> Roads = new();
    public Dictionary<(int, int), double> Tension = new(); public List<SimWar> Wars = new();
    public int Fought, Treaties, Tributes, Annexed, Emptied, Burned, Taken, Freed, WarDead, LandMoved;
    public int Trips, CartTrips, Robbed, Guarded; public double FoodMoved, FoodEaten;
    private readonly SimRandom rng; private readonly SimConfig c; private int day;

    public SimRegion(ulong seed, SimConfig config, int towns, double side)
    {
        c = config; rng = new SimRandom(seed * 7919 + 13);
        double climate = rng.Range(5, 12);
        for (int i = 0; i < towns; i++)
        {
            var site = SimSite.Random(rng) with { MeanTemp = climate + rng.Range(-2, 2) };
            var t = TownSimulation.Found($"Town {i + 1}", seed * 1000 + (ulong)i, c, site);
            for (int tries = 0; tries < 50; tries++)
            { t.X = rng.Range(0, side); t.Z = rng.Range(0, side); if (Towns.All(o => Distance(o, t) > 1500)) break; }
            double[] pull = { site.Soil * 1.3, site.Forest * 0.8, rng.Range(0.4, 1.2), rng.Range(0.4, 1.2) };
            for (int k = 0; k < 4; k++) t.Ore[k] = rng.Chance(c.OreChance[k]);
            t.KnownFor = Array.IndexOf(pull, pull.Max());
            if (!c.Character) t.Cultish = rng.Chance(0.03);
            Towns.Add(t);
        }
    }

    public static double Distance(SimTown a, SimTown b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    private static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);

    public void RunDay()
    {
        foreach (var t in Towns) TownSimulation.RunDay(t, c);
        if (day % c.DaysPerYear == 0)
        {
            // Half of a good or bad year is shared by the whole region
            double shared = rng.Gauss();
            foreach (var t in Towns) t.YearYield = Math.Clamp(1 + c.HarvestSwing * (0.7 * shared + 0.7 * rng.Gauss()), 0.25, 1.75);
        }
        if (c.Trade) { Scout(); Arrive(); Send(); }
        if (c.Wars) War();
        if (c.Tech) foreach (var t in Towns.Where(t => !t.Fallen)) Learn(t);
        day++;
    }

    /// <summary>Towns learn of each other when a scout gets home; one trip finds the nearest unknown town.</summary>
    private void Scout()
    {
        for (int i = 0; i < Towns.Count; i++)
        {
            var t = Towns[i];
            if (t.Fallen || Adults(t) < 6 || !rng.Chance(1.0 / 30)) continue;
            int best = Enumerable.Range(0, Towns.Count).Where(j => j != i && !Towns[j].Fallen && !Known.Contains(Key(i, j)) && Distance(t, Towns[j]) < c.TradeReach)
                .OrderBy(j => Distance(t, Towns[j])).DefaultIfEmpty(-1).First();
            if (best >= 0 && rng.Chance(0.6)) Known.Add(Key(i, best));
        }
    }

    /// <summary>Whether a town can get what a step needs: copper; an alloy metal; iron; good fuel. From its land, or a neighbour it trades with.</summary>
    private bool CanGet(int i, int ore) => Towns[i].Ore[ore] || c.OreByTrade && Enumerable.Range(0, Towns.Count).Any(j =>
        j != i && !Towns[j].Fallen && Towns[j].Ore[ore] && Towns[j].Best >= Math.Min(ore, 1) && Roads.GetValueOrDefault(Key(i, j)) > 0.15);

    /// <summary>How full a town's land is: 1 = as many people as it can feed.</summary>
    private double Crowding(SimTown t) => Math.Clamp(t.People.Count * c.NeedPerDay * c.DaysPerYear / TownPlanner.YearlyFood(t, c), 0, 1.5);

    private void War()
    {
        if (day % 10 == 0)
            foreach (var key in Known)
            {
                var (a, b) = (Towns[key.Item1], Towns[key.Item2]); double far = Distance(a, b);
                if (a.Fallen || b.Fallen || far > c.WarReach || a.Overlord == b || b.Overlord == a) { Tension.Remove(key); continue; }
                double want = Math.Max(0, Crowding(a) - 0.75) + Math.Max(0, Crowding(b) - 0.75);
                double now = Tension.GetValueOrDefault(key) + c.TensionRate * 0.045 * want * (1.4 - far / c.WarReach) - 0.006 - 0.012 * Roads.GetValueOrDefault(key);
                Tension[key] = now = Math.Max(0, now);
                if (now > 1 && Adults(a) >= 8 && Adults(b) >= 8 && !Wars.Any(w => w.A == key.Item1 || w.B == key.Item1 || w.A == key.Item2 || w.B == key.Item2) && rng.Chance(0.1))
                { Wars.Add(new SimWar { A = key.Item1, B = key.Item2, Start = day }); Fought++; a.Note("went to war"); b.Note("went to war"); }
            }
        foreach (var w in Wars.ToList())
        {
            var (a, b) = (Towns[w.A], Towns[w.B]);
            if (a.Fallen || b.Fallen) { Wars.Remove(w); continue; }
            int d = day - w.Start;
            if (d > 0 && d % 7 == 0)
            {
                // A raid or skirmish: the stronger side usually wins, and both are hurt
                double sa = Strength(w.A, w.B) * rng.Range(0.6, 1.4), sb = Strength(w.B, w.A) * rng.Range(0.6, 1.4);
                var (win, lose) = sa > sb ? (a, b) : (b, a); w.Score += sa > sb ? 1 : -1;
                int before = a.DangerDeaths + b.DangerDeaths;
                TownDanger.Hurt(win, c, 0.05); TownDanger.Hurt(lose, c, 0.13);
                WarDead += a.DangerDeaths + b.DangerDeaths - before;
                double loot = lose.Goods[Good.Grain] * 0.06; win.Goods.Add(Good.Grain, lose.Goods.Take(Good.Grain, loot));
            }
            if (d >= 28) { Wars.Remove(w); End(w); }
        }
        if (day % c.DaysPerYear == 70)
            foreach (var t in Towns.Where(t => t.Overlord != null && !t.Fallen))
            {
                var lord = t.Overlord!;
                if (lord.Fallen || (Adults(t) >= Adults(lord) && rng.Chance(0.3))) { t.Overlord = null; t.Cap = int.MaxValue; Freed++; t.Note("threw off its overlord"); continue; }
                lord.Goods.Add(Good.Grain, t.Goods.Take(Good.Grain, t.Goods[Good.Grain] * c.YearlyTribute));
                t.Cap = SimTown.StageMost[Math.Max(0, SimTown.StageOf(lord.People.Count) - 1)];
            }
    }

    /// <summary>Fighting strength, with help from close trading partners who aren't friends of the other side too.</summary>
    private double Strength(int i, int foe)
    {
        double s = TownDanger.Defence(Towns[i], c);
        if (c.AlliesHelp) s += Enumerable.Range(0, Towns.Count).Where(j => j != i && j != foe && !Towns[j].Fallen && Roads.GetValueOrDefault(Key(i, j)) > 0.5 && Roads.GetValueOrDefault(Key(foe, j)) < 0.3).Take(2).Sum(j => TownDanger.Defence(Towns[j], c) * 0.12);
        return s;
    }

    private void End(SimWar w)
    {
        var (win, lose) = w.Score > 0 ? (Towns[w.A], Towns[w.B]) : (Towns[w.B], Towns[w.A]);
        Tension[Key(w.A, w.B)] = 0;
        if (Math.Abs(w.Score) < 2) { Treaties++; return; }
        if (Math.Abs(w.Score) < 4)                                                  // only a clean sweep ends a town
        {
            Tributes++; win.Goods.Add(Good.Grain, lose.Goods.Take(Good.Grain, 40 * c.NeedPerDay));
            int land = lose.Site.MaxPlots / 10; LandMoved += land;
            lose.Site = lose.Site with { MaxPlots = lose.Site.MaxPlots - land }; win.Site = win.Site with { MaxPlots = win.Site.MaxPlots + land };
            return;
        }
        double roll = rng.Value();
        if (win.Cultish || roll < 0.1)                                              // people abducted
        {
            foreach (var p in lose.People.Where(p => lose.IsAdult(p, c)).OrderBy(p => p.Id).Take(3).ToList())
            {
                TownSimulation.Remove(lose, c, p, "taken by raiders"); Taken++;
                if (!win.Cultish && win.People.Count < c.MaxPeople) { p.Partner = -1; win.People.Add(p); }
            }
        }
        if (roll < 0.65) { Annexed++; lose.Overlord = win; lose.Cap = SimTown.StageMost[Math.Max(0, SimTown.StageOf(win.People.Count) - 1)]; lose.Note("annexed"); }
        else
        {
            if (roll < 0.85) Emptied++; else Burned++;
            foreach (var p in lose.People.ToList())
            {
                var home = Towns.Where(t => t != lose && t != win && !t.Fallen && t.People.Count < c.MaxPeople).OrderBy(t => Distance(t, lose)).FirstOrDefault();
                lose.People.Remove(p); if (home != null && rng.Chance(roll < 0.85 ? 0.8 : 0.5)) { p.Partner = -1; p.Mother = p.Father = -1; home.People.Add(p); }
            }
            lose.Fallen = true; lose.FallenDay = lose.Day; lose.Cause = "war"; lose.Note(roll < 0.85 ? "emptied by war" : "burned in war");
        }
    }

    private void Learn(SimTown t)
    {
        int i = Towns.IndexOf(t), year = c.DaysPerYear;
        var adults = t.People.Where(p => t.IsAdult(p, c)).ToList(); if (adults.Count == 0) return;
        int known = adults.Max(p => p.Craft);
        if (known < t.Best) { t.Setbacks++; t.Progress = 0; t.Note($"lost the craft of {Steps[t.Best]}"); }
        t.Best = known;
        if (known < 4 && adults.Count >= c.StepAdults[known] && TownPlanner.FoodDays(t, c) > 10 && Enumerable.Range(0, known + 1).All(o => CanGet(i, o)))
        {
            bool neighbour = Enumerable.Range(0, Towns.Count).Any(j => Towns[j].Best > known && !Towns[j].Fallen && Roads.GetValueOrDefault(Key(i, j)) > 0.15);
            bool book = c.Books && t.Books > known;
            t.Progress += (book ? 3 : neighbour ? 1.5 : 1) / (c.StepYears[known] * year);
            if (t.Progress >= 1)
            {
                var smith = adults.OrderByDescending(p => p.Craft).ThenByDescending(p => p.Practice[(int)Work.Build]).First();
                smith.Craft = t.Best = known + 1; t.Progress = 0;
                if (t.FirstAt[known + 1] < 0) { t.FirstAt[known + 1] = day; t.Note($"learned to work {Steps[known + 1]}"); } else t.Recovered++;
            }
        }
        if (t.Best == 0) return;
        if (c.Apprentices && adults.Count >= 7 && adults.Count(p => p.Craft == t.Best) < 2 && rng.Chance(0.6 / year))
            adults.Where(p => p.Craft < t.Best).OrderByDescending(p => p.DiesOn).First().Craft = t.Best;
        if (c.Books && adults.Count >= 9 && t.Books < t.Best && rng.Chance(0.5 / year)) t.Books = t.Best;
        if (t.Books > 0 && t.LastRaidDay == day && rng.Chance(0.08)) { t.Books = 0; t.Note("lost its books in a raid"); }
    }

    public static readonly string[] Steps = { "stone", "copper", "bronze", "iron", "steel" };

    private int Adults(SimTown t) => t.People.Count(p => t.IsAdult(p, c));

    private void Send()
    {
        for (int i = 0; i < Towns.Count; i++)
        {
            var t = Towns[i];
            if (t.Fallen || Adults(t) < 5 || OnTheRoad.Any(v => v.From == t)) continue;
            double days = TownPlanner.FoodDays(t, c), spare = (days - TownPlanner.FoodWanted(t, c) - 12) * TownPlanner.DailyNeed(t, c);
            if (spare < 25 * c.NeedPerDay) { Run(i, t, days); continue; }
            // The neighbour who needs it most, for the distance
            var to = Enumerable.Range(0, Towns.Count).Where(j => j != i && !Towns[j].Fallen && Known.Contains(Key(i, j)) && !OnTheRoad.Any(v => v.To == Towns[j]))
                .Select(j => (j, lack: 1 - TownPlanner.FoodDays(Towns[j], c) / TownPlanner.FoodWanted(Towns[j], c), far: Distance(t, Towns[j])))
                .Where(x => x.lack > 0.35).OrderByDescending(x => x.lack - x.far / 20000).Select(x => ((int j, double lack, double far)?)x).FirstOrDefault();
            if (to is not { } b) { Run(i, t, days); continue; }
            var key = Key(i, b.j); double road = Roads.GetValueOrDefault(key);
            bool cart = c.Carts && road >= 0.5 && spare > 90 * c.NeedPerDay;
            int walkers = cart ? 2 : Math.Min(3, Adults(t) / 3 + 1), guards = c.CaravanGuards && t.TripsLost > 0 && Adults(t) >= 8 ? 2 : 0;
            double price = 0.15 * (1 + 2 * b.lack) / c.NeedPerDay;                   // gears per unit of satiety
            var buyer = Towns[b.j];
            double canPay = buyer.Gears + Math.Max(0, buyer.Goods[Good.Tools] - Adults(buyer)) * 1.5;
            double load = Math.Min(Math.Min(spare, (cart ? c.CartLoad : walkers * c.PackLoad) * c.NeedPerDay), canPay / price);
            if (load < 12 * c.NeedPerDay) continue;
            int trip = (int)Math.Ceiling(b.far / c.BlocksPerDay);
            var v = new SimCaravan { From = t, To = buyer, Arrives = day + trip, Cart = cart, Guards = guards };
            v.Crew = t.People.Where(p => t.IsAdult(p, c) && p.AwayUntil <= day).OrderByDescending(p => p.Id).Take(walkers + guards).ToList();
            foreach (var p in v.Crew) p.AwayUntil = day + 2 * trip;
            v.Food = t.Goods.Take(Good.Grain, load); v.Food += t.Goods.Take(Good.Veg, load - v.Food);
            v.Paid = price;
            OnTheRoad.Add(v); t.Exposed = v; buyer.Exposed = v; t.TripsOut++; Trips++; if (cart) CartTrips++; if (guards > 0) Guarded++;
            Roads[key] = Math.Min(1, road + c.RoadPerTrip);
        }
        foreach (var k in Roads.Keys.ToList()) Roads[k] *= 0.999;                    // grows over if unused
    }

    /// <summary>A regular run of wares to a neighbour known for something else. Busy roads pull more traffic.</summary>
    private void Run(int i, SimTown t, double foodDays)
    {
        if (c.GoodsRunDays <= 0 || foodDays < 12 || Adults(t) < 6 || !rng.Chance(1 / c.GoodsRunDays)) return;
        int j = Enumerable.Range(0, Towns.Count).Where(j => j != i && !Towns[j].Fallen && Known.Contains(Key(i, j)) && Towns[j].KnownFor != t.KnownFor)
            .OrderBy(j => Distance(t, Towns[j]) * (1.2 - 0.5 * Roads.GetValueOrDefault(Key(i, j)))).DefaultIfEmpty(-1).First();
        if (j < 0) return;
        var key = Key(i, j); double road = Roads.GetValueOrDefault(key); bool cart = c.Carts && road >= 0.5 && Adults(t) >= 8;
        int guards = c.CaravanGuards && t.TripsLost > 0 && Adults(t) >= 8 ? 1 : 0, trip = (int)Math.Ceiling(Distance(t, Towns[j]) / c.BlocksPerDay);
        var v = new SimCaravan { From = t, To = Towns[j], Arrives = day + trip, Cart = cart, Guards = guards, Wares = cart ? 100 : 30 };
        v.Crew = t.People.Where(p => t.IsAdult(p, c) && p.AwayUntil <= day).OrderByDescending(p => p.Id).Take(2 + guards).ToList();
        foreach (var p in v.Crew) p.AwayUntil = day + 2 * trip;
        OnTheRoad.Add(v); t.Exposed = v; Towns[j].Exposed = v; t.TripsOut++; Trips++; if (cart) CartTrips++; if (guards > 0) Guarded++;
        Roads[key] = Math.Min(1, road + c.RoadPerTrip);
    }

    private void Arrive()
    {
        foreach (var v in OnTheRoad.Where(v => v.Arrives <= day).ToList())
        {
            OnTheRoad.Remove(v);
            if (v.Robbed) Robbed++;
            if (v.To.Fallen) { if (!v.From.Fallen) v.From.Goods.Add(Good.Grain, v.Food); continue; }
            double due = v.Food * v.Paid, gears = Math.Min(due, v.To.Gears);
            v.To.Gears -= gears; v.From.Gears += gears;
            double tools = v.To.Goods.Take(Good.Tools, (due - gears) / 1.5); v.From.Goods.Add(Good.Tools, tools);
            v.To.Goods.Add(Good.Grain, v.Food); FoodMoved += v.Food;
        }
    }
}
