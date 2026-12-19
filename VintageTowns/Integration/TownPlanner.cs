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
        town.FoodDaysNow = view.Stores.FoodDays(town.Npcs.Count, mod.Config.SatietyPerDay);
        Morale.UpTo(town, today, p => Needs.Hunger(p, hours), rng);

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
    }

    private static string Article(string word) => ("aeiou".Contains(word[0]) ? "an " : "a ") + word;
}
