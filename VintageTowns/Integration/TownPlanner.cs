using System;
using System.Linq;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Planning;

namespace VintageTowns.Integration;

/// <summary>
/// Hands out main jobs and keeps moods, behind <see cref="TownsConfig.PlannerAssignsJobs"/>. The rules are in
/// <see cref="Adviser"/> and <see cref="Morale"/>; this only applies them to a loaded town.
/// </summary>
public class TownPlanner
{
    private readonly ICoreServerAPI api;
    private readonly VintageTownsModSystem mod;
    private readonly Random rng = new();

    public TownPlanner(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        this.api = api;
        this.mod = mod;
    }

    public bool Enabled => mod.Config.PlannerAssignsJobs;

    /// <summary>Brings a town's moods up to today and gives out any jobs it needs filled.</summary>
    public void Run(TownData town)
    {
        if (!Enabled || town.Npcs.Count == 0) return;
        if (mod.AwaitingCatchUp(town)) return;          // hunger isn't settled until the time away has been eaten
        if (mod.Books?.View(town) is not { } view) return;

        var calendar = api.World.Calendar;
        int today = (int)calendar.TotalDays;
        double hours = calendar.TotalHours;
        bool wasShort = town.Rallying;
        town.FoodDaysNow = view.Stores.FoodDays(town.Mouths, mod.Config.SatietyPerDay);
        if (town.Rallying != wasShort)
            api.Logger.Notification("[VintageTowns] {0}: {1:0.#} days of food; {2}", town.Name, town.FoodDaysNow,
                town.Rallying ? "food is short, building is on hold (decision 409)" : "enough again, building goes on");
        int last = town.MoodDay;
        Morale.UpTo(town, today, p => Needs.Hunger(p, hours), rng);
        // A new morning seen through, not one made up after time away: the hungry may give up (decision 725)
        if (last == today - 1) mod.Leaving?.Morning(town, today);
        if (town.Npcs.Count == 0) return;

        foreach (var change in Adviser.JobChanges(view))
        {
            var p = change.Person;
            string was = Jobs.Describe(p.Job);
            p.Job = change.Job;
            p.JobSetDay = calendar.TotalDays;
            mod.Reservations.ReleaseAll(p.Id);
            TownRegistry.Record(town, calendar.TotalDays, $"{p.Name} became {Article(change.Job)} ({change.Reason})");
            api.Logger.Notification("[VintageTowns] {0}: {1} was {2}, now {3} ({4})", town.Name, p.Name, was, change.Job, change.Reason);
        }

        HandOutDuties(town, view, today);
    }

    /// <summary>
    /// Settles the two projects and hands out the day's duties: each morning, and again the moment a need turns into an
    /// emergency. People keep to their duty for the day (docs/PLANNER.md sections 3 and 4).
    /// </summary>
    private void HandOutDuties(TownData town, TownView view, int today)
    {
        var needs = Adviser.Needs(view);
        bool emergency = needs.Any(n => n.Urgency >= 1);
        // A floor starting to wait on earth is also worth a fresh look; not its ending, or the digger would be pulled about
        if (town.DutyDay == today && town.DutyEmergency == emergency && (town.DutyEarth || !view.SiteNeedsEarth)) return;
        town.DutyEarth = view.SiteNeedsEarth;

        var plan = Helping.Plan(view, needs, town.PlanNeed, town.SmallPlanNeed);
        town.PlanNeed = plan.Large?.Code ?? "";
        town.SmallPlanNeed = plan.Small?.Code ?? "";
        town.DutyDay = today;
        town.DutyEmergency = emergency;
        double now = api.World.Calendar.TotalDays;

        foreach (var d in plan.Duties)
        {
            var p = d.Person;
            string before = Helping.JobToday(p, today);
            p.DutyJob = d.Job;
            p.DutyDay = today;
            p.DutyNeed = d.Need;
            if (before == d.Job) continue;
            mod.Reservations.ReleaseAll(p.Id);
            if (d.Helping)
            {
                TownRegistry.Record(town, now, $"{p.Name} helps as {Article(d.Job)} today ({d.Reason})");
                api.Logger.Notification("[VintageTowns] {0}: {1} ({2}) helps as {3} today: {4}", town.Name, p.Name, Jobs.Describe(p.Job), d.Job, d.Reason);
            }
        }
    }

    private static string Article(string word) => ("aeiou".Contains(word[0]) ? "an " : "a ") + word;
}
