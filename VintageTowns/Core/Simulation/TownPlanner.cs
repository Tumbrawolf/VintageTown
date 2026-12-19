using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Simulation;

/// <summary>Something the town wants done today: how urgent (0 to 1) and how many hours.</summary>
public record Demand(string What, Work Job, double Urgency, double Hours);

/// <summary>Turns a town's state into today's work (docs/PLANNER.md: ledger, needs, projects, jobs).</summary>
public static class TownPlanner
{
    public static double DailyNeed(SimTown t, SimConfig c) => c.NeedPerDay * t.People.Sum(p => t.IsAdult(p, c) ? 1 : c.ChildNeed);
    public static double FoodStock(SimTown t, SimConfig c) =>
        t.Goods[Good.Forage] + t.Goods[Good.Veg] + t.Goods[Good.Grain] * (t.HasPot ? c.PotBonus : 1);
    public static double FoodDays(SimTown t, SimConfig c) => FoodStock(t, c) / Math.Max(1, DailyNeed(t, c));

    public static int WinterDays(SimTown t, SimConfig c) =>
        Enumerable.Range(0, c.DaysPerYear).Count(d => !t.Site.Grows(d, c.DaysPerYear));

    /// <summary>Days until food next comes in from the fields, judging by crops in the ground or the next spring.</summary>
    public static int DaysToHarvest(SimTown t, SimConfig c)
    {
        double left = t.Crops.Count > 0 ? c.GrowDays * (1 - t.Crops.Max(x => x.Growth)) : c.GrowDays;
        int d = 0;
        while (left > 0 && d < 2 * c.DaysPerYear) { if (t.Site.Grows(t.Day + d, c.DaysPerYear)) left--; d++; }
        return d;
    }

    /// <summary>How many days of food the town wants to hold today.</summary>
    public static double FoodWanted(SimTown t, SimConfig c)
    {
        int winter = WinterDays(t, c);
        double spec = 10 + winter * AutumnRise(t, c);
        return c.LookAheadToHarvest ? Math.Max(spec, DaysToHarvest(t, c) + 10) : spec;
    }

    /// <summary>0 in spring and early summer, rising to 1 at the start of winter, falling as winter passes.</summary>
    public static double AutumnRise(SimTown t, SimConfig c)
    {
        int y = c.DaysPerYear, d = t.Day % y, summer = y / 4, winterDays = WinterDays(t, c);
        if (winterDays == 0) return 0;
        if (!t.Site.Grows(t.Day, y))
        {
            int left = 0; while (!t.Site.Grows(t.Day + left, y)) left++;
            return (double)left / winterDays;
        }
        int toWinter = 0; while (t.Site.Grows(t.Day + toWinter, y)) toWinter++;
        return d < summer && toWinter > y / 4 ? 0 : Math.Clamp(1 - toWinter / (y * 0.4), 0, 1);
    }

    public static double PlotsWanted(SimTown t, SimConfig c)
    {
        int grow = c.DaysPerYear - WinterDays(t, c);
        double harvests = Math.Max(1, Math.Floor(grow / (c.GrowDays * 1.25)));
        double perPlot = (c.GrainPerPlot + c.VegPerPlot) / 2 * (0.4 + 0.6 * t.Fertility) * t.Site.Soil * 1.3;
        return Math.Min(t.Site.MaxPlots, DailyNeed(t, c) * c.DaysPerYear * 1.25 / (harvests * perPlot));
    }

    /// <summary>Food the land could give in an average year if every suitable plot were farmed, plus some foraging.</summary>
    public static double YearlyFood(SimTown t, SimConfig c)
    {
        int grow = c.DaysPerYear - WinterDays(t, c);
        double harvests = Math.Floor(grow / (c.GrowDays * 1.25));
        double farm = t.Site.MaxPlots * harvests * (c.GrainPerPlot + c.VegPerPlot) / 2 * 0.94 * t.Site.Soil * 1.3;
        double forage = 220000 * t.Site.Forage * 0.02 * grow * 0.3;     // what regrows, less what spoils or isn't found
        return farm + forage;
    }

    public static double Margin(SimTown t, SimConfig c) => c.Leaders && t.Leader != null ? c.LeaderMargin[(int)t.Leader.Style] : c.LimitMargin;

    /// <summary>Room for one more, counting children as the adults they'll become.</summary>
    public static bool CanGrow(SimTown t, SimConfig c) =>
        FoodDays(t, c) >= c.FoodDaysForGrowth && t.Day - t.LastHungryDay > 10 && t.People.Count < Math.Min(c.MaxPeople, t.Cap)
        && (!c.KnowsItsLimit || (t.People.Count + 1) * c.NeedPerDay * c.DaysPerYear * Margin(t, c) <= YearlyFood(t, c));

    /// <summary>Whether a crop planted today ripens before frost, with the farmer's 25% margin.</summary>
    public static bool CanPlant(SimTown t, SimConfig c) =>
        Enumerable.Range(0, (int)(c.GrowDays * 1.25)).All(d => t.Site.Grows(t.Day + d, c.DaysPerYear));

    public static void ChooseProject(SimTown t, SimConfig c)
    {
        if (t.Project != null) return;
        double food = FoodDays(t, c);
        if (food < 3) return;                                   // emergencies first
        var adults = t.People.Where(p => t.IsAdult(p, c)).ToList();

        if (!t.HasWell && !t.Site.Water && t.Longhouses > 0)
            t.Project = new SimProject { Kind = "well", Earth = 30, Logs = 6, Labour = 25 };
        else if (t.Longhouses == 0 && food > 6 && t.People.Count >= 2)
            t.Project = new SimProject { Kind = "longhouse", Earth = 180, Grass = 540, Logs = 12, Labour = 30 };
        else if (t.LonghousePeople > t.Beds - (food > c.FoodDaysForGrowth ? 1 : 0) && t.Longhouses > 0 && t.People.Count < c.MaxPeople)
            t.Project = new SimProject { Kind = "longhouse", Earth = 180, Grass = 540, Logs = 12, Labour = 30 };
        else if (!t.HasPot && t.Longhouses > 0)
            t.Project = new SimProject { Kind = "pots", Earth = 20, Grass = 20, Firewood = 25, Labour = 12 };
        else
        {
            var a = adults.FirstOrDefault(p => p.Partner >= 0 && !t.Huts.Any(h => h.A == p.Id || h.B == p.Id));
            if (a != null && t.Longhouses > 0)
                t.Project = new SimProject { Kind = "hut", Earth = 113, Grass = 324, Logs = 8, Labour = 16, CoupleA = a.Id, CoupleB = a.Partner };
        }
        if (t.Project == null && c.Leaders && t.Leader?.Style == LeaderType.Glory && t.Longhouses > 0 && t.Day - t.LastMonument > 50)
            t.Project = new SimProject { Kind = "monument", Earth = 250, Logs = 40, Labour = 90 };
        if (t.Project != null) t.Project.Started = t.Day;
    }

    public static List<Demand> Demands(SimTown t, SimConfig c)
    {
        var list = new List<Demand>();
        void Want(string what, Work job, double u, double h) { if (h > 0.01 && u > 0) list.Add(new(what, job, Math.Clamp(u, 0, 1), h)); }
        int y = c.DaysPerYear;
        bool warm = t.Site.Grows(t.Day, y);
        double need = DailyNeed(t, c), food = FoodDays(t, c), wanted = FoodWanted(t, c);
        double foodUrgency = food < 3 ? 1 : Math.Clamp(1 - food / wanted, 0, 0.9);

        // Field
        Want("harvest", Work.Farm, 0.95, t.Crops.Where(x => x.Growth >= 1).Sum(x => x.Plots) * 0.06);
        double planted = t.Crops.Sum(x => x.Plots);
        if (warm && CanPlant(t, c)) Want("plant", Work.Farm, 0.85, (t.Plots - planted) * 0.07);
        if (warm) Want("tend", Work.Farm, 0.55, planted * (t.Site.Water || t.HasWell ? 0.012 : 0.03));
        if (warm) Want("till", Work.Farm, 0.45 + 0.4 * foodUrgency, Math.Clamp(PlotsWanted(t, c) - t.Plots, 0, 60) * 0.15);

        // Forage
        double perHour = c.ForagePerHour * t.Site.Forage * Season(t, c) * t.ForageStock;
        if (perHour > 8) Want("forage", Work.Gather, foodUrgency, Math.Min(60, Math.Max(0, (wanted - food) * need) / perHour));

        if (c.Hunting && t.GameStock > c.LeaveGame + 0.02)
            Want("hunt", Work.Gather, foodUrgency * 0.95, Math.Min(25, Math.Max(0, (wanted - food) * need) / (c.MeatPerHour * t.GameStock)));

        // Firewood
        double perDay = FirewoodPerDay(t, c, cold: true);
        double fwWanted = 5 * FirewoodPerDay(t, c, !warm) + WinterDays(t, c) * perDay * AutumnRise(t, c);
        double fwShort = fwWanted - t.Goods[Good.Firewood];
        double fwUrgency = !warm && t.Goods[Good.Firewood] < 3 * perDay ? 0.92 : Math.Clamp(fwShort / Math.Max(1, fwWanted), 0, 0.8);
        double logsNeeded = Math.Max(0, fwShort / c.FirewoodPerLog + (t.Project?.Logs ?? 0) - t.Goods[Good.Logs]);
        Want("fell trees", Work.Wood, Math.Max(fwUrgency, t.Project?.Logs > t.Goods[Good.Logs] ? 0.5 : 0), logsNeeded / (c.LogsPerHour * t.Site.Forest));
        Want("split firewood", Work.Wood, fwUrgency + 0.02, Math.Min(Math.Max(0, fwShort), t.Goods[Good.Logs] * c.FirewoodPerLog) / 40);

        // Project
        if (t.Project is { } p)
        {
            double u = p.Kind == "longhouse" && t.Longhouses == 0 ? 0.6 : 0.5;
            Want("dig", Work.Dig, u, (p.Earth - t.Goods[Good.Earth]) / c.EarthPerHour);
            if (warm) Want("cut grass", Work.Gather, u, (p.Grass - t.Goods[Good.Grass]) / c.GrassPerHour);
            if (Ready(t, p)) Want("build " + p.Kind, Work.Build, u + 0.05, p.Labour - p.DoneLabour);
        }

        Want("repair", Work.Build, 0.8, t.Repairs);

        // Tools
        int adults = t.People.Count(x => t.IsAdult(x, c));
        double tools = t.Goods[Good.Tools];
        Want("make tools", Work.Build, tools < adults * 0.5 ? 0.9 : tools < adults * 2 ? 0.5 : 0, adults * 2 - tools);

        // Between chores the town keeps ahead on water
        if (!t.Site.Water && !t.HasWell) Want("carry water", Work.Gather, 0.9, 0.3 * t.People.Count);
        return list.OrderByDescending(d => d.Urgency).ToList();
    }

    public static bool Ready(SimTown t, SimProject p) =>
        t.Goods[Good.Earth] >= p.Earth && t.Goods[Good.Grass] >= p.Grass && t.Goods[Good.Logs] >= p.Logs && t.Goods[Good.Firewood] >= p.Firewood;

    public static double Season(SimTown t, SimConfig c)
    {
        double temp = t.Site.Normal(t.Day, c.DaysPerYear) + t.YearTemp;
        return Math.Clamp((temp + 2) / 14, 0.06, 1);
    }

    public static double FirewoodPerDay(SimTown t, SimConfig c, bool cold)
    {
        double cook = 2 + t.People.Count * 0.2;
        return cold ? cook + (t.Longhouses > 0 ? t.Longhouses * 8 : t.Shelters * 3) + t.Huts.Count * 4 : cook;
    }

    /// <summary>
    /// Gives people to today's demands, most urgent first. Specialists go first; others help if their
    /// own work is clearly less urgent (by 0.2), or once their own work is done.
    /// </summary>
    public static List<(SimPerson who, Demand what, double hours, double skill)> Assign(SimTown t, SimConfig c, List<Demand> demands)
    {
        var plan = new List<(SimPerson, Demand, double, double)>();
        var left = demands.Select(d => d.Hours).ToArray();
        double OwnUrgency(SimPerson p) { double u = 0; for (int i = 0; i < demands.Count; i++) if (demands[i].Job == p.Job && left[i] > 0.01) u = Math.Max(u, demands[i].Urgency); return u; }
        void Give(SimPerson p, int i)
        {
            bool adult = t.IsAdult(p, c), own = adult && p.Job == demands[i].Job;
            double skill = adult ? (own ? 1 : c.HelperSkill) * (0.9 + 0.4 * p.Practice[(int)demands[i].Job] / (p.Practice[(int)demands[i].Job] + 300)) : 0.4;
            double h = Math.Min(p.HoursLeft, left[i] / skill);
            if (h <= 0.001) return;
            p.HoursLeft -= h; left[i] -= h * skill; plan.Add((p, demands[i], h, skill));
        }
        var workers = t.People.Where(p => p.HoursLeft > 0).OrderBy(p => p.Id).ToList();
        for (int i = 0; i < demands.Count; i++)
        {
            foreach (var p in workers.Where(p => t.IsAdult(p, c) && p.Job == demands[i].Job)) Give(p, i);
            foreach (var p in workers.Where(p => t.IsAdult(p, c) && p.Job != demands[i].Job))
                if (left[i] > 0.01 && OwnUrgency(p) + 0.2 <= demands[i].Urgency) Give(p, i);
        }
        for (int i = 0; i < demands.Count; i++)
            foreach (var p in workers)
                if (left[i] > 0.01 && (t.IsAdult(p, c) || demands[i].Job is Work.Gather)) Give(p, i);
        return plan;
    }

    /// <summary>Main jobs: reviewed each season, or when someone is gone. Every job covered if there are enough people.</summary>
    public static void ReviewJobs(SimTown t, SimConfig c, bool force)
    {
        if (!force && t.Day - t.LastJobReview < c.DaysPerYear / 4) return;
        t.LastJobReview = t.Day;
        var free = t.People.Where(p => t.IsAdult(p, c)).OrderBy(p => p.Id).ToList();
        int n = free.Count;
        // Order jobs are filled in; PLANNER.md: below five, the builder also digs, then the gatherer also cuts wood.
        Work[] order = { Work.Farm, Work.Gather, Work.Build, Work.Wood, Work.Dig, Work.Farm, Work.Gather, Work.Farm, Work.Build, Work.Wood };
        for (int i = 0; i < n; i++)
        {
            var job = order[i % order.Length];
            var best = free.OrderByDescending(p => p.Practice[(int)job] + (p.Job == job ? 100 : 0)).ThenBy(p => p.Id).First();
            best.Job = job; free.Remove(best);
        }
    }
}
