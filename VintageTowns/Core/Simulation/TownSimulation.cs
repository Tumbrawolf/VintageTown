using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Simulation;

/// <summary>Runs a sleeping town one in-game day at a time (docs/SIMULATION.md section 2).</summary>
public static class TownSimulation
{
    public static SimTown Found(string name, ulong seed, SimConfig c, SimSite? site = null)
    {
        var rng = new SimRandom(seed);
        var t = new SimTown { Name = name, Rng = rng, Site = Scaled(site ?? SimSite.Random(rng), c), ChildDays = (int)(c.ChildYears * c.DaysPerYear) };
        for (int i = 0; i < c.StartPeople; i++)
        {
            var p = new SimPerson { Id = t.NextId++, Male = i % 2 == 0, Born = -t.ChildDays - 1, Founder = true };
            GiveLife(t, c, p, false);
            p.Practice[(int)(Work)(i % 5)] = 150;
            t.People.Add(p);
        }
        t.Shelters = (c.StartPeople + 1) / 2;
        t.Plots = c.StartPlots;
        t.Crops.Add(new SimCrop { Plots = c.StartPlots, Grain = false, Growth = 0.3 });
        double food = c.StartFoodDays * c.NeedPerDay * c.StartPeople;
        t.Goods.Add(Good.Grain, food * 0.6); t.Goods.Add(Good.Veg, food * 0.4);
        t.Goods.Add(Good.Tools, c.StartPeople); t.Goods.Add(Good.Firewood, 30);
        TownPlanner.ReviewJobs(t, c, true);
        t.Note($"founded by {c.StartPeople} people");
        t.Peak = c.StartPeople;
        return t;
    }

    /// <summary>Rolls a lifespan. Adults who arrive or found a town are already part-way through theirs.</summary>
    private static void GiveLife(SimTown t, SimConfig c, SimPerson p, bool newborn)
    {
        if (c.LifeMax <= 0) return;
        double life = c.LifeYears(t.Rng.Value());
        if (!newborn) p.Born = t.Day - (int)(t.Rng.Range(c.ChildYears, life * 0.7) * c.DaysPerYear) - 1;
        p.DiesOn = p.Born + (int)(life * c.DaysPerYear);
    }

    private static void OldAge(SimTown t, SimConfig c)
    {
        foreach (var p in t.People.Where(p => t.Day >= p.DiesOn).ToList()) { t.AgeDeaths++; Remove(t, c, p, "died of old age"); }
    }

    private static void Spirits(SimTown t, SimConfig c)
    {
        foreach (var p in t.People.Where(p => p.Nature == 0))
        { p.Nature = Math.Clamp(t.Rng.Gauss() * 9, -20, 20) + 0.001; p.Steady = t.Rng.Range(0.6, 1.4); }
        int deaths = t.HungerDeaths + t.DangerDeaths + t.AgeDeaths - t.MoodDeaths, raids = t.RaidsSeen - t.MoodRaids, births = t.Births - t.MoodBirths, homes = t.Longhouses + t.Huts.Count;
        double news = -deaths * 100.0 / Math.Max(4, t.People.Count) - raids * 10 + births * 6 + (homes > t.MoodLong ? 4 : 0);
        t.MoodDeaths += deaths; t.MoodRaids += raids; t.MoodBirths += births; t.MoodLong = homes;
        double food = TownPlanner.FoodDays(t, c);
        bool feast = c.Feasts && t.Day - t.LastFeast > 25 && food > TownPlanner.FoodWanted(t, c) && food > 12 && t.Day - t.LastHungryDay > 10;
        if (feast) { t.LastFeast = t.Day; t.FeastsHeld++; news += 9; t.Goods.Take(Good.Veg, TownPlanner.DailyNeed(t, c) * 0.6); }
        int kinds = (t.Goods[Good.Forage] > 50 ? 1 : 0) + (t.Goods[Good.Veg] > 50 ? 1 : 0) + (t.Goods[Good.Grain] > 50 ? 1 : 0);
        double around = t.People.Average(p => p.Mood);
        foreach (var p in t.People)
        {
            p.Grief = p.Grief * 0.95 + news;
            bool hut = t.Huts.Any(h => t.LivesIn(p, h));
            double home = hut ? 5 : t.Longhouses > 0 ? 1 : -3, cold = Math.Min(3, p.ColdNights) * -3;
            p.Mood = Moods.NextDay(p.Mood, p.Nature, Moods.Food(p.Short, kinds) + home + cold + p.Grief, around, p.Steady);
            p.Morale = p.Mood / 100;
            t.MoodSum += p.Mood; t.MoodDays++; if (p.Mood < 35) t.LowDays++;
        }
    }

    /// <summary>Fear and faith, and traits moved by what happens to the town.</summary>
    private static void Character(SimTown t, SimConfig c)
    {
        if (t.Day == 0)
        {
            for (int k = 0; k < 4; k++) t.Trait[k] = t.Nature[k] = Math.Clamp(t.Rng.Gauss() * 0.35, -0.9, 0.9);
            t.Cultish = t.Rng.Chance(c.CultStart); if (t.Cultish) t.CultBy[0]++;
        }
        int deaths = t.HungerDeaths + t.DangerDeaths - t.SeenDeaths, raids = t.RaidsSeen - t.SeenRaids, trips = t.TripsOut - t.SeenTrips, joined = t.Joined - t.SeenJoined;
        t.SeenDeaths += deaths; t.SeenRaids += raids; t.SeenTrips += trips; t.SeenJoined += joined;
        void Push(int k, double by) { t.Trait[k] = Math.Clamp(t.Trait[k] + by * c.TraitPush * (1 - Math.Abs(t.Trait[k])), -1, 1); }
        Push(0, raids * 0.12); Push(2, -raids * 0.06); Push(2, joined * 0.06); Push(1, trips * 0.012); Push(3, deaths * 0.05);
        if (t.Day % 30 == 0 && raids == 0 && t.Day - t.LastRaidDay > c.DaysPerYear) Push(0, -0.03);
        for (int k = 0; k < 4; k++) t.Trait[k] += (t.Nature[k] - t.Trait[k]) * c.TraitReturn;

        bool storm = t.Day == t.NextStorm;
        t.Fear = Math.Max(0, t.Fear + deaths * 0.22 * 8 / Math.Max(5, t.People.Count) + raids * 0.05 + (storm && !t.Cultish ? 0.06 : 0) - c.FearFades);
        double open = 1 + 0.5 * t.Trait[3];                                     // devout towns turn sooner
        if (!t.Cultish)
        {
            t.Blight = Math.Max(0, t.Blight - 0.1 / c.DaysPerYear);
            if (t.Fear * open > 1) Turn(1);
            else if (t.Rng.Chance(c.PreachersPerYear / c.DaysPerYear) && t.Rng.Chance((0.15 + t.Fear) * open * (1 + 0.4 * t.Trait[2]))) Turn(2);
        }
        else
        {
            t.CultDays++;
            t.Blight = Math.Min(0.4, t.Blight + c.BlightPerYear / c.DaysPerYear);
            if (t.Rng.Chance(c.CultBreaksPerYear / c.DaysPerYear * (0.3 + t.Blight * 5))) { t.Cultish = false; t.CultsEnded++; t.Fear = 0; t.Note("turned from the storm"); }
        }
        void Turn(int how) { t.Cultish = true; t.CultBy[how]++; t.CultFrom = t.Day; t.Fear = 0; t.Note(how == 1 ? "turned to the storm out of fear" : "won over by a preacher"); }
    }

    /// <summary>A yearly gathering picks the leader; a crisis calls one early. People judge by how life has been.</summary>
    private static void Lead(SimTown t, SimConfig c)
    {
        foreach (var p in t.People.Where(p => p.Likeable == 0))
        {
            p.Likeable = t.Rng.Range(0.2, 1);
            double roll = t.Rng.Value();
            p.Style = c.OnlyLeader >= 0 ? (LeaderType)c.OnlyLeader : roll < 0.4 ? LeaderType.Plain : (LeaderType)(1 + (int)((roll - 0.4) / 0.15));
        }
        var adults = t.People.Where(p => t.IsAdult(p, c)).ToList();
        if (adults.Count == 0) return;
        double mood = adults.Average(p => p.Morale);
        if (t.Leader != null && t.People.Contains(t.Leader))
        {
            t.DaysLed[(int)t.Leader.Style]++;
            double drift = (mood - 0.6) * 0.01 + t.Leader.Style switch { LeaderType.Greedy => -0.004, LeaderType.Glory => 0.001, LeaderType.Steward => -0.0005, _ => 0 };
            t.Support = Math.Clamp(t.Support + drift, 0, 1);
        }
        bool gone = t.Leader == null || !t.People.Contains(t.Leader), crisis = t.Day - t.LedSince > 20 && (t.Support < 0.15 || adults.Average(p => p.Short) > 5);
        if (!gone && (!c.CanReplaceLeaders || (t.Day % c.DaysPerYear != 60 && !crisis))) return;
        t.Gatherings++;
        var best = adults.Where(p => p != t.Leader || !crisis).OrderByDescending(p => p == t.Leader ? t.Support + 0.1 : p.Likeable * 0.7).FirstOrDefault() ?? adults[0];
        if (best == t.Leader) return;
        if (!gone) { t.Ousted++; if (t.Leader!.Style == LeaderType.Greedy) t.Leader.Likeable *= 0.4; else t.Leader.Likeable *= 0.7; }
        t.Leader = best; t.Support = 0.6; t.LedSince = t.Day;
    }

    private static SimSite Scaled(SimSite s, SimConfig c) => s with { MaxPlots = (int)(s.MaxPlots * c.LandScale) };

    public static void RunDay(SimTown t, SimConfig c)
    {
        if (t.Fallen) return;
        if (t.Day % c.DaysPerYear == 0)
        {
            t.YearTemp = t.Rng.Gauss() * 1.5;
            t.YearYield = Math.Clamp(1 + t.Rng.Gauss() * c.HarvestSwing, 0.25, 1.75);
            if (t.HasPot && t.Rng.Chance(0.35)) t.HasPot = false;
        }
        if (c.Character) Character(t, c);
        if (c.Leaders) Lead(t, c);
        TownPlanner.ReviewJobs(t, c, false);
        TownPlanner.ChooseProject(t, c);
        if (c.Moods) Spirits(t, c);
        DoWork(t, c);
        Land(t, c);
        Eat(t, c);
        Warmth(t, c);
        Families(t, c);
        Arrivals(t, c);
        Danger(t, c);
        if (c.Raids) TownDanger.RunDay(t, c);
        OldAge(t, c);
        t.Peak = Math.Max(t.Peak, t.People.Count);
        int adults = t.People.Count(p => t.IsAdult(p, c));
        if (adults <= 1) Fall(t, adults == 0 ? "nobody left" : "last one walked away");
        t.Day++;
    }

    private static void DoWork(SimTown t, SimConfig c)
    {
        foreach (var p in t.People)
        {
            double speed = p.Short >= c.StopAt ? 0 : p.Short >= c.VerySlowAt ? 0.5 : p.Short >= c.SlowAt ? 0.75 : 1;
            if (p.ColdNights >= 3) speed *= 0.75;
            if (!c.Moods) { if (p.Morale < 0.3) speed *= 0.85; }
            else
            {
                bool rally = c.RallyInEmergency && TownPlanner.FoodDays(t, c) < 5;
                speed *= Moods.WorkSpeed(p.Mood);
                if (t.Rng.Chance(Moods.SkipChance(p.Mood, rally))) { speed = 0; t.Skipped++; }
            }
            p.HoursLeft = p.AwayUntil > t.Day ? 0 : t.IsAdult(p, c) ? c.WorkHours * speed : t.IsHelper(p, c) ? 4 * speed : 0;
        }
        if (c.Raids) foreach (var g in TownDanger.Guards(t, c)) g.HoursLeft = 0;       // on watch
        var demands = TownPlanner.Demands(t, c);
        foreach (var (who, what, hours, skill) in TownPlanner.Assign(t, c, demands))
        {
            who.Practice[(int)what.Job] += hours;
            double wear = hours / (c.ToolLifeHours * (1 + t.Best * 1.5)), had = t.Goods.Take(Good.Tools, what.What is "make tools" or "forage" or "carry water" ? 0 : wear);
            double tool = what.What is "make tools" or "forage" or "carry water" || had >= wear * 0.99 ? 1 : 0.4;   // bare hands
            Apply(t, c, what.What, hours * skill * tool);
        }
    }

    private static void Apply(SimTown t, SimConfig c, string what, double h)
    {
        switch (what)
        {
            case "harvest": Harvest(t, c, h / 0.06); break;
            case "plant":
                double n = Math.Min(h / 0.07, t.Plots - t.Crops.Sum(x => x.Plots));
                if (n > 0)
                {
                    // Vegetables early, grain for the last sowing because it keeps
                    bool last = !Enumerable.Range(0, (int)(c.GrowDays * 2.5)).All(d => t.Site.Grows(t.Day + d, c.DaysPerYear));
                    double g = last ? 0.8 : 0.5;
                    Sow(t, n * g, true); Sow(t, n * (1 - g), false);
                }
                break;
            case "till": t.Plots = Math.Min(t.Site.MaxPlots, t.Plots + h / 0.15); break;
            case "tend": break;                                 // counted in Land
            case "forage":
                double got = h * c.ForagePerHour * t.Site.Forage * TownPlanner.Season(t, c) * t.ForageStock;
                t.Goods.Add(Good.Forage, got);
                t.ForageStock = Math.Max(0.05, t.ForageStock - got / (220000 * t.Site.Forage));
                break;
            case "hunt":
                double meat = Math.Min(h * c.MeatPerHour * t.GameStock, Math.Max(0, t.GameStock - c.LeaveGame) * c.GameLand);
                t.Goods.Add(Good.Forage, meat); t.MeatTaken += meat; t.GameStock = Math.Max(0.02, t.GameStock - meat / c.GameLand);
                break;
            case "fell trees": t.Goods.Add(Good.Logs, h * c.LogsPerHour * t.Site.Forest); break;
            case "split firewood": t.Goods.Add(Good.Firewood, t.Goods.Take(Good.Logs, h * 40 / c.FirewoodPerLog) * c.FirewoodPerLog); break;
            case "dig": t.Goods.Add(Good.Earth, h * c.EarthPerHour); break;
            case "cut grass": t.Goods.Add(Good.Grass, h * c.GrassPerHour); break;
            case "make tools": t.Goods.Add(Good.Tools, h); break;
            case "carry water": break;
            case "repair": t.Repairs = Math.Max(0, t.Repairs - h); break;
            default: if (t.Project is { } p) { p.DoneLabour += h; if (p.DoneLabour >= p.Labour - 0.01) Finish(t, p); } break;
        }
    }

    private static void Sow(SimTown t, double plots, bool grain)
    {
        var same = t.Crops.FirstOrDefault(x => x.Grain == grain && x.Growth < 0.02);
        if (same != null) same.Plots += plots; else t.Crops.Add(new SimCrop { Plots = plots, Grain = grain });
    }

    private static void Harvest(SimTown t, SimConfig c, double plots)
    {
        foreach (var crop in t.Crops.Where(x => x.Growth >= 1).ToList())
        {
            double n = Math.Min(plots, crop.Plots); if (n <= 0) break;
            double y = (crop.Grain ? c.GrainPerPlot : c.VegPerPlot) * (0.4 + 0.6 * t.Fertility) * t.Site.Soil * 1.3 * t.YearYield
                * (t.Site.Water || t.HasWell ? 1 : 0.65);
            double skim = c.Leaders && t.Leader?.Style == LeaderType.Greedy ? c.GreedyTake : 0; t.Skimmed += n * y * skim;
            if (c.Character) y *= (1 - t.Blight) * (t.Cultish ? 1 - c.Offerings : 1);
            t.Goods.Add(crop.Grain ? Good.Grain : Good.Veg, n * y * (1 - skim));
            t.Fertility = Math.Max(0.1, t.Fertility - 0.12 * n / Math.Max(1, t.Plots));
            crop.Plots -= n; plots -= n;
            if (crop.Plots < 0.01) t.Crops.Remove(crop);
        }
    }

    private static void Finish(SimTown t, SimProject p)
    {
        t.Goods.Take(Good.Earth, p.Earth); t.Goods.Take(Good.Grass, p.Grass); t.Goods.Take(Good.Logs, p.Logs); t.Goods.Take(Good.Firewood, p.Firewood);
        switch (p.Kind)
        {
            case "longhouse":
                t.Longhouses++;
                t.Note(t.Longhouses == 1 ? "finished the longhouse" : "built another longhouse");
                if (t.Shelters > 0) { t.Goods.Add(Good.Earth, t.Shelters * 15); t.Shelters = 0; }
                break;
            case "hut": if (t.People.Any(x => x.Id == p.CoupleA) && t.People.Any(x => x.Id == p.CoupleB)) t.Huts.Add(new SimHut { A = p.CoupleA, B = p.CoupleB }); break;
            case "monument": t.Monuments++; t.LastMonument = t.Day; if (t.Monuments == 1) t.Note("raised a monument"); break;
            case "well": t.HasWell = true; t.Note("dug a well"); break;
            case "pots": t.HasPot = true; break;
        }
        t.Project = null;
    }

    private static void Land(SimTown t, SimConfig c)
    {
        double temp = t.Site.Normal(t.Day, c.DaysPerYear) + t.YearTemp;
        foreach (var crop in t.Crops) if (temp > 5 && crop.Growth < 1) crop.Growth += 1.0 / c.GrowDays;
        if (temp < -1 && t.Crops.Count > 0)
        {
            double lost = t.Crops.Sum(x => x.Plots); t.Crops.Clear();
            if (lost > 10) t.Note("lost a crop to frost");
        }
        t.Fertility = Math.Min(1, t.Fertility + 0.004);
        t.GameStock = Math.Min(1, t.GameStock + c.GameRegrowth * t.GameStock * (1 - t.GameStock) * 4);
        if (temp > 5) t.ForageStock = Math.Min(1, t.ForageStock + 0.02);
        t.Goods.Take(Good.Forage, t.Goods[Good.Forage] * c.SpoilForage);
        t.Goods.Take(Good.Veg, t.Goods[Good.Veg] * c.SpoilVeg);
        t.Goods.Take(Good.Grain, t.Goods[Good.Grain] * c.SpoilGrain);
    }

    private static void Eat(SimTown t, SimConfig c)
    {
        double need = TownPlanner.DailyNeed(t, c), ration = 1;
        if (c.Rationing)
        {
            double covers = TownPlanner.FoodDays(t, c) / Math.Max(1, TownPlanner.DaysToHarvest(t, c));
            if (covers < 1 && !t.Site.Grows(t.Day, c.DaysPerYear)) ration = Math.Clamp(covers, 0.7, 1);
        }
        double want = need * ration, ate = t.Goods.Take(Good.Forage, want);
        ate += t.Goods.Take(Good.Veg, want - ate);
        double pot = t.HasPot ? c.PotBonus : 1;
        ate += t.Goods.Take(Good.Grain, (want - ate) / pot) * pot;
        double fed = need > 0 ? ate / need : 1;

        if (fed < 0.99) { if (fed < 0.5 && t.Day - t.LastHungryDay > 30) t.Note($"went hungry ({t.People.Count} people)"); t.LastHungryDay = t.Day; }
        foreach (var p in t.People.ToList())
        {
            // Three quarters of a meal holds a person steady; below that hunger grows.
            if (fed >= 0.95) p.Short = Math.Max(0, p.Short - c.HungerRecovery);
            else if (fed < 0.7) p.Short += 1 - fed / 0.7;
            p.Morale = Math.Clamp(p.Morale + (p.Short >= c.VerySlowAt ? -0.03 : fed >= 0.95 ? 0.01 : -0.002), 0, 1);
            if (!t.IsAdult(p, c)) continue;
            if (p.Short >= c.DeathAt && t.Day - t.LastDeathDay >= 2 && t.Rng.Chance(0.03 + 0.01 * (p.Short - c.DeathAt)))
            { t.HungerDeaths++; t.LastDeathDay = t.Day; Remove(t, c, p, "starved"); }
            else if (p.Short >= c.LeaveAt && t.People.Contains(p) && t.Day - t.LastLeftDay >= c.DaysBetweenLeaving && t.Rng.Chance(c.LeaveChancePerDay))
            { t.Left++; t.LastLeftDay = t.Day; Remove(t, c, p, "left hungry"); }
        }
    }

    private static void Warmth(SimTown t, SimConfig c)
    {
        double temp = t.Site.Normal(t.Day, c.DaysPerYear) + t.YearTemp;
        double need = TownPlanner.FirewoodPerDay(t, c, temp < 2), got = t.Goods.Take(Good.Firewood, need);
        bool cold = temp < 0 && got < need * 0.8;
        foreach (var p in t.People) { p.ColdNights = cold ? p.ColdNights + 1 : 0; if (cold) p.Morale = Math.Max(0, p.Morale - 0.01); }
    }

    private static bool Related(SimTown t, SimPerson a, SimPerson b) =>
        a.Mother == b.Id || a.Father == b.Id || b.Mother == a.Id || b.Father == a.Id
        || (a.Mother >= 0 && (a.Mother == b.Mother || a.Father == b.Father));

    private static void Families(SimTown t, SimConfig c)
    {
        foreach (var kid in t.People.Where(p => !p.Founder && t.Day - p.Born == t.ChildDays && p.Mother >= 0).ToList())
            TownPlanner.ReviewJobs(t, c, true);
        if (!c.Families) return;
        var single = t.People.Where(p => t.IsAdult(p, c) && p.Partner < 0).ToList();
        if (t.Longhouses > 0 && t.Day - t.LastHungryDay > 10 && t.Rng.Chance(c.CoupleChancePerDay))
        {
            var pairs = (from a in single where a.Male from b in single where !b.Male && !Related(t, a, b) select (a, b)).ToList();
            if (pairs.Count > 0)
            {
                var (a, b) = pairs[(int)(t.Rng.Value() * pairs.Count)];
                a.Partner = b.Id; b.Partner = a.Id;
            }
        }
        foreach (var h in t.Huts)
        {
            var mother = t.People.FirstOrDefault(p => !p.Male && (p.Id == h.A || p.Id == h.B));
            if (mother == null || !t.People.Any(p => p.Id == mother.Partner)) continue;
            var kids = t.People.Where(p => p.Mother == mother.Id).ToList();
            if (kids.Count(k => t.Day - k.Born < t.ChildDays) >= 2 || t.People.Count >= c.MaxPeople) continue;
            if (kids.Count > 0 && t.Day - kids.Max(k => k.Born) < c.BirthGapDays) continue;
            if (!TownPlanner.CanGrow(t, c)) continue;
            if (!t.Rng.Chance(c.BirthChancePerDay)) continue;
            t.People.Add(new SimPerson { Id = t.NextId++, Male = t.Rng.Chance(0.5), Born = t.Day, Mother = mother.Id, Father = mother.Partner });
            GiveLife(t, c, t.People[^1], true);
            if (t.Births++ == 0) t.Note("first child born");
            break;
        }
    }

    private static void Arrivals(SimTown t, SimConfig c)
    {
        if (!t.Rng.Chance(c.NewcomersPerYear / c.DaysPerYear)) return;
        if (t.LonghousePeople >= t.Beds || !TownPlanner.CanGrow(t, c)) return;
        t.People.Add(new SimPerson { Id = t.NextId++, Male = t.Rng.Chance(0.5), Born = t.Day - t.ChildDays - 1, Founder = true });
        GiveLife(t, c, t.People[^1], false);
        t.Joined++;
        TownPlanner.ReviewJobs(t, c, true);
        if (t.Joined == 1) t.Note("took in a newcomer");
    }

    private static void Danger(SimTown t, SimConfig c)
    {
        foreach (var p in t.People.Where(p => t.IsAdult(p, c)).ToList())
            if (t.Rng.Chance(c.DangerDeathsPerPersonYear / c.DaysPerYear)) { t.DangerDeaths++; Remove(t, c, p, "killed outside"); }
    }

    internal static void Remove(SimTown t, SimConfig c, SimPerson p, string how)
    {
        t.People.Remove(p);
        if (how == "starved" || t.People.Count < 8) t.Note($"one person {how} ({t.People.Count} remain)");
        var partner = t.People.FirstOrDefault(x => x.Partner == p.Id);
        if (partner != null) partner.Partner = -1;
        t.Huts.RemoveAll(h => (h.A == p.Id || h.B == p.Id) && !t.People.Any(x => x.Id == h.A || x.Id == h.B));
        if (how == "left hungry" && partner != null) { t.Left++; t.People.Remove(partner); }      // families go together
        foreach (var kid in t.People.Where(k => !t.IsAdult(k, c) && (k.Mother == p.Id || k.Father == p.Id)).ToList())
            if (how == "left hungry") { t.People.Remove(kid); t.Left++; }
        foreach (var x in t.People) x.Morale = Math.Max(0, x.Morale - (how == "left hungry" ? 0.05 : how == "died of old age" ? 0.04 : 0.12));
        TownPlanner.ReviewJobs(t, c, true);
    }

    private static void Fall(SimTown t, string cause)
    {
        t.Fallen = true; t.FallenDay = t.Day;
        t.FellUnder = t.Leader != null ? (int)t.Leader.Style : -1;
        t.Cause = t.HungerDeaths + t.Left > t.DangerDeaths ? "hunger" : t.AgeDeaths > t.DangerDeaths ? "age" : "danger";
        t.Note($"abandoned: {cause}");
    }
}
