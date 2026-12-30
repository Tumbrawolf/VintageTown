using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Planning;

public enum ProjectSize { Large, Small }

/// <summary>What one person does today, and for which need.</summary>
public class Duty
{
    public NpcData Person { get; init; } = new();
    /// <summary>The work they do today: their own job, or the job they're helping with.</summary>
    public string Job { get; set; } = Jobs.None;
    /// <summary>The need this work answers; empty when they just carry on with their own work.</summary>
    public string Need { get; set; } = "";
    public bool Helping { get; set; }
    public string Reason { get; set; } = "";
}

/// <summary>The town's day: up to one large and one small project, and who works on what.</summary>
public class DayPlan
{
    public Need? Large { get; init; }
    public Need? Small { get; init; }
    public List<Duty> Duties { get; init; } = new();
}

/// <summary>
/// Two projects at a time, and who works on them (docs/PLANNER.md sections 3 and 4). Everyone works on the most
/// urgent need their own job can answer; if their job can't help with the top project they go to the next need on
/// the list that it can. Only when a need is urgent does the planner pull other people off their work to help.
/// Pure rules: nothing here knows about the game.
/// </summary>
public static class Helping
{
    /// <summary>With this many days of food in store, the builder cuts grass for a waiting roof rather than gathering food (decision 551).</summary>
    public const double ThatchFoodDays = 2;

    public static bool KeepThatching(double foodDays, bool atRoof) => atRoof && foodDays >= ThatchFoodDays;

    /// <summary>The most dry grass a builder goes on cutting for before getting back up to build.</summary>
    public const int ThatchLoad = 64;

    /// <summary>
    /// Whether a builder is to go and cut grass rather than build: once there is not enough for the next pieces, and then until
    /// there is a good load (or all the roof wants), so nobody walks to and fro for a handful.
    /// </summary>
    public static bool CutForRoof(bool cutting, int held, int wanted, int batch) =>
        held < Math.Min(wanted, cutting ? ThatchLoad : batch);

    /// <summary>From this urgency the planner pulls extra people onto a project, up to half the town.</summary>
    public const double DragUrgency = 0.8;

    /// <summary>Helpers do farming, felling and building at this speed (the game's own work isn't theirs). Gathering is for anyone.</summary>
    public const double HelperPace = 0.7;

    /// <summary>Jobs whose own work answers a need.</summary>
    public static string[] RoleJobs(string need) => need switch
    {
        "food" => new[] { Jobs.Farmer, Jobs.Gatherer, Jobs.Hunter },
        "seeds" => new[] { Jobs.Gatherer },
        "shelter" => new[] { Jobs.Woodcutter },
        "storage" => new[] { Jobs.Woodcutter },
        "growth" => new[] { Jobs.Farmer },
        _ when need.StartsWith("tool:") => new[] { Jobs.Crafter, Jobs.Gatherer },
        _ => Array.Empty<string>(),
    };

    /// <summary>The work anyone can do to help with a need: haul, gather and fetch, or fell for building.</summary>
    public static string HelperWork(string need) => need switch
    {
        "shelter" or "storage" => Jobs.Woodcutter,
        _ => Jobs.Gatherer,
    };

    public static ProjectSize SizeOf(string need) => need switch
    {
        "food" or "shelter" or "growth" => ProjectSize.Large,
        _ => ProjectSize.Small,
    };

    /// <summary>How many people a need wants once it's urgent enough to pull them in.</summary>
    public static int Wanted(Need need, int people) =>
        need.Urgency >= 1 ? people : need.Urgency >= DragUrgency ? (people + 1) / 2 : 0;

    /// <summary>The large and the small project, each keeping to what it was doing unless something is clearly worse.</summary>
    public static (Need? large, Need? small) Slots(IReadOnlyList<Need> needs, string? largeNow, string? smallNow) =>
        (Adviser.Choose(needs.Where(n => SizeOf(n.Code) == ProjectSize.Large).ToList(), largeNow),
         Adviser.Choose(needs.Where(n => SizeOf(n.Code) == ProjectSize.Small).ToList(), smallNow));

    /// <summary>The work an assigned duty means today. Duties only last the day they were given.</summary>
    public static string JobToday(NpcData p, int today) => p.DutyJob != "" && p.DutyDay == today ? p.DutyJob : p.Job;

    public static DayPlan Plan(TownView v, IReadOnlyList<Need> needs, string? largeNow, string? smallNow)
    {
        var (large, small) = Slots(needs, largeNow, smallNow);
        var plan = new DayPlan { Large = large, Small = small };

        // The order people look down: the two projects, then the rest by urgency
        var order = new List<Need>();
        order.AddRange(new[] { large, small }.Where(n => n != null).Cast<Need>().OrderByDescending(n => n.Urgency));
        order.AddRange(needs.Where(n => !order.Contains(n)));

        var duties = v.People.ToDictionary(p => p, p => new Duty { Person = p, Job = p.Job, Reason = "carries on with their own work" });
        plan.Duties.AddRange(duties.Values);
        double Urgency(string code) => code == "" ? -1 : needs.FirstOrDefault(n => n.Code == code)?.Urgency ?? -1;

        // Everyone goes to the first need their own job can answer
        foreach (var p in v.People.Where(p => p.Job != Jobs.None))
        {
            var need = order.FirstOrDefault(n => RoleJobs(n.Code).Contains(p.Job));
            if (need == null) continue;
            duties[p].Need = need.Code;
            duties[p].Reason = $"{p.Job} work answers {need.Name.ToLowerInvariant()}";
        }

        // Pull more people in when a project is urgent, never taking the only worker from a need that's just as urgent
        bool Protected(NpcData p, Need slot) => duties[p].Need != "" && Urgency(duties[p].Need) >= Math.Max(0.5, slot.Urgency)
            && duties.Values.Count(d => d.Need == duties[p].Need) == 1;
        // While food is short the town's only farmer stays on the fields (decision 570)
        var farmers = v.People.Where(p => p.Job == Jobs.Farmer).ToList();
        var onlyFarmer = farmers.Count == 1 && v.Stores.FoodDays(v.People.Count, v.SatietyPerDay) < TownData.RallyBelowFoodDays ? farmers[0] : null;
        foreach (var slot in new[] { large, small }.Where(s => s != null).Cast<Need>())
        {
            int missing = Wanted(slot, v.People.Count) - duties.Values.Count(d => d.Need == slot.Code);
            var candidates = v.People
                // Only the digger brings earth, so while a floor waits on it they keep digging short of an emergency (decision 541)
                .Where(p => !(v.SiteNeedsEarth && p.Job == Jobs.Digger && slot.Urgency < 1))
                .Where(p => !p.JobPinned && p != onlyFarmer && p.Job != Jobs.None && duties[p].Need != slot.Code
                            && (slot == large || duties[p].Need != large?.Code) && !Protected(p, slot))
                .OrderBy(p => Urgency(duties[p].Need)).ThenBy(p => p.Id, StringComparer.Ordinal);
            foreach (var p in candidates.Take(Math.Max(0, missing)).ToList())
            {
                var d = duties[p];
                d.Job = HelperWork(slot.Code);
                d.Need = slot.Code;
                d.Helping = d.Job != p.Job;
                d.Reason = $"pulled onto {slot.Name.ToLowerInvariant()}, which is urgent ({slot.Urgency * 100:0}%)";
            }
        }
        return plan;
    }
}
