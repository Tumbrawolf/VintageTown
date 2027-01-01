using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Planning;

/// <summary>What the planner knows about a town. Plain facts, so it works the same awake or asleep.</summary>
public class TownView
{
    public List<NpcData> People { get; init; } = new();
    public Ledger Stores { get; init; } = new();
    public Season Season { get; init; } = new(108, -1, 0, 0);
    public double SatietyPerDay { get; init; } = 500;
    public int UsableBeds { get; init; }
    public int StorageCount { get; init; }
    /// <summary>Blocks of marked farmland.</summary>
    public int FieldPlots { get; init; }
    public bool HasGatheringArea { get; init; }
    /// <summary>Tools in people's hands, by the same codes as the ledger ("tool:axe").</summary>
    public Dictionary<string, int> HeldTools { get; init; } = new();
    /// <summary>The game day. The default is far enough on that no job is held back by the once-a-season rule.</summary>
    public double Today { get; init; } = 1_000_000;
    /// <summary>Game day someone last died or left; 0 = nobody has.</summary>
    public double LastLossDay { get; init; }
    /// <summary>The town has digging to do: the building pile wants soil, or a road is waiting to be laid.</summary>
    public bool DigWork { get; init; }
    /// <summary>The building site is waiting on earth for its floor, and there isn't enough in store.</summary>
    public bool SiteNeedsEarth { get; init; }
}

/// <summary>Something the town needs: how much (0 to 1), why, and what it would do about it.</summary>
public record Need(string Code, string Name, double Urgency, string Reason, string Project);

/// <summary>A change of main job the town would make.</summary>
public record JobChange(NpcData Person, string Job, string Reason);

/// <summary>
/// The town planner, advice only for now: it works out what the town would do and why, and changes
/// nothing (docs/PLANNER.md, steps 2 and 3).
/// </summary>
public static class Adviser
{
    /// <summary>Below this many days of food, everything else waits.</summary>
    public const double FoodEmergencyDays = 3;

    /// <summary>Field blocks that feed one person for a year. From tools/TownSim; to be measured in game.</summary>
    public const int PlotsPerPerson = 35;

    /// <summary>A new need must be this much more urgent before plans change.</summary>
    public const double SwitchMargin = 0.2;

    public const double FreeStorageWanted = 0.2;
    public const double FoodDaysForGrowth = 15;

    /// <summary>Tools each job can't do without.</summary>
    private static readonly (string job, string tool, string name)[] JobTools =
    {
        (Jobs.Woodcutter, "tool:axe", "axe"),
        (Jobs.Farmer, "tool:hoe", "hoe"),
        (Jobs.Digger, "tool:shovel", "shovel"),
        (Jobs.Hunter, "tool:spear", "spear"),
    };

    public static List<Need> Needs(TownView v)
    {
        var needs = new List<Need>();
        int people = v.People.Count;
        if (people == 0) return needs;

        void Want(string code, string name, double urgency, string reason, string project)
        {
            if (urgency > 0.005) needs.Add(new Need(code, name, Math.Clamp(urgency, 0, 1), reason, project));
        }

        // Food
        double days = v.Stores.FoodDays(people, v.SatietyPerDay), wanted = v.Season.FoodDaysWanted();
        double food = days < FoodEmergencyDays ? 1 : Math.Clamp(1 - days / wanted, 0, 0.9);
        Want("food", "Food", food, $"{days:0.#} days of food, wants {wanted:0} ({v.Season.Describe()})", FoodProject(v));

        // Shelter
        int noBed = people - Math.Min(people, v.UsableBeds);
        if (noBed > 0)
        {
            double share = (double)noBed / people;
            Want("shelter", "Shelter", v.Season.IsWinter ? 0.95 : 0.4 + 0.4 * share,
                $"{noBed} of {people} people have no bed in an enclosed room",
                noBed >= 3 ? "Build a longhouse" : "Add a bed to an enclosed room, or build a hut");
        }

        // Tools
        foreach (var (job, tool, name) in JobTools)
        {
            int workers = v.People.Count(p => p.Job == job);
            if (workers == 0) continue;
            int have = (int)v.Stores[tool] + (v.HeldTools.TryGetValue(tool, out int held) ? held : 0);
            if (have < workers) Want(tool, "Tools", 0.85, $"{workers} {job}(s) but {have} {name}(s)", $"Make {Article(name)}");
            else if (have < workers + 1) Want(tool, "Tools", 0.35, $"no spare {name}", $"Make a spare {name}");
        }

        // Seeds
        if (v.FieldPlots > 0 && v.People.Any(p => p.Job == Jobs.Farmer) && v.Stores["seeds"] < 1)
            Want("seeds", "Seeds", 0.6, "a field, but no seeds in store", "Gather or trade for seeds");

        // Storage
        if (v.StorageCount == 0) Want("storage", "Storage", 0.9, "nowhere to keep anything", "Set up a basket or chest");
        else if (v.Stores.Slots > 0)
        {
            double free = (double)v.Stores.FreeSlots / v.Stores.Slots;
            if (free < FreeStorageWanted)
                Want("storage", "Storage", 0.7 * (1 - free / FreeStorageWanted) + 0.1, $"{v.Stores.FreeSlots} of {v.Stores.Slots} slots free", "Add a chest");
        }

        // Growth, only once nothing else presses
        if (needs.All(n => n.Urgency < 0.3))
        {
            bool bed = v.UsableBeds > people, fed = days >= FoodDaysForGrowth;
            Want("growth", "Growth", 0.2,
                bed && fed ? "food is secure and a bed is free" : "all is well, but there's " + (fed ? "no spare bed" : "not enough food for one more"),
                bed && fed ? "Ready to take in a newcomer" : fed ? "Build a spare bed" : "Enlarge the field");
        }

        return needs.OrderByDescending(n => n.Urgency).ThenBy(n => n.Code, StringComparer.Ordinal).ToList();
    }

    private static string FoodProject(TownView v)
    {
        int plots = v.People.Count * PlotsPerPerson;
        if (!v.Season.IsWinter)
        {
            if (v.FieldPlots == 0) return $"Start a field of about {plots} plots";
            if (!v.People.Any(p => p.Job == Jobs.Farmer)) return "Put someone to work in the field";
            if (v.FieldPlots < plots * 0.8) return $"Enlarge the field from {v.FieldPlots} to about {plots} plots";
        }
        if (!v.HasGatheringArea) return "Choose a gathering area";
        return v.People.Any(p => p.Job == Jobs.Gatherer) ? "Gather more; send helpers" : "Put someone to gathering";
    }

    /// <summary>
    /// The need the town acts on. It keeps to what it was doing unless something is clearly more urgent,
    /// except that running out of food always comes first.
    /// </summary>
    public static Need? Choose(IReadOnlyList<Need> needs, string? current)
    {
        var top = needs.FirstOrDefault();
        var now = needs.FirstOrDefault(n => n.Code == current);
        if (top == null || now == null || top.Urgency >= 1) return top;
        return top.Urgency >= now.Urgency + SwitchMargin ? top : now;
    }

    /// <summary>
    /// Every role has someone, filled in this order when there are too few people (decision 439). Whoever's role has nothing to do
    /// drops to other work on the day, so the job itself stays filled.
    /// </summary>
    private static readonly string[] EveryRole = { Jobs.Farmer, Jobs.Gatherer, Jobs.Woodcutter, Jobs.Builder, Jobs.Digger, Jobs.Cook, Jobs.Hunter, Jobs.Crafter, Jobs.Guard, Jobs.Miner, Jobs.Potter, Jobs.Smith, Jobs.Tailor, Jobs.Prospector, Jobs.Scout };

    /// <summary>A town smaller than this keeps no hunter.</summary>
    public const int HunterTown = 6, PotterTown = 9, CookTown = 8;

    /// <summary>A town smaller than this leaves the crafting to its gatherers.</summary>
    public const int CrafterTown = 7;

    /// <summary>A town smaller than this keeps no miner.</summary>
    public const int MinerTown = 8;

    /// <summary>A town smaller than this keeps no smith; the potter it needs comes first.</summary>
    public const int SmithTown = 10;

    /// <summary>A town smaller than this keeps no tailor.</summary>
    public const int TailorTown = 12;

    /// <summary>Once every role is filled, further people go round these.</summary>
    private static readonly string[] Extra = { Jobs.Farmer, Jobs.Gatherer, Jobs.Farmer, Jobs.Gatherer, Jobs.Woodcutter };

    /// <summary>Main jobs the town would change, moving as few people as possible.</summary>
    public static List<JobChange> JobChanges(TownView v)
    {
        var every = EveryRole.Where(j => (j != Jobs.Cook || v.People.Count >= CookTown) && (j != Jobs.Hunter || v.People.Count >= HunterTown) && (j != Jobs.Potter || v.People.Count >= PotterTown) && (j != Jobs.Crafter || v.People.Count >= CrafterTown) && (j != Jobs.Miner || v.People.Count >= MinerTown) && (j != Jobs.Smith || v.People.Count >= SmithTown) && (j != Jobs.Tailor || v.People.Count >= TailorTown))
            // A guard at eight, then one more for every six (decision 112)
            .SelectMany(j => j == Jobs.Guard ? Enumerable.Repeat(j, Guarding.Wanted(v.People.Count)) : new[] { j }).ToArray();
        var want = Enumerable.Range(0, v.People.Count)
            .Select(i => i < every.Length ? every[i] : Extra[(i - every.Length) % Extra.Length]).ToList();
        var roles = want.Distinct().ToList();
        // People who can't change (pinned, or changed lately) hold their jobs first, so the rest fill what's left
        foreach (var p in v.People.Where(p => !CanChangeJob(p, v))) want.Remove(p.Job);
        var free = new List<NpcData>();
        foreach (var p in v.People.Where(p => CanChangeJob(p, v))) if (!want.Remove(p.Job)) free.Add(p);

        // People without a job first, then whoever is doubled up
        var changes = new List<JobChange>();
        var job = v.People.ToDictionary(p => p, p => p.Job);
        void Give(NpcData p, string to)
        {
            bool nobody = job.Values.All(j => j != to);
            job[p] = to;
            changes.Add(new JobChange(p, to, nobody ? $"nobody is {Article(to)}" : $"the town needs another {to}"));
        }
        // A grown child's first job leans to a parent's craft, where that is one the town wants (decision 643)
        var left = want.ToList();
        foreach (var p in free.OrderBy(p => p.Job == Jobs.None ? 0 : 1).Take(want.Count).ToList())
        {
            if (left.Count == 0) break;
            string craft = p.Job == Jobs.None
                ? v.People.Where(o => p.Parents.Contains(o.Id) && left.Contains(o.Job)).Select(o => o.Job).FirstOrDefault() ?? left[0]
                : left[0];
            left.Remove(craft);
            Give(p, craft);
        }

        // A role still empty is filled from a job that has two or more, however lately they took it up
        foreach (var role in roles)
        {
            if (job.Values.Contains(role)) continue;
            var spare = v.People.Where(p => !p.JobPinned && changes.All(c => c.Person != p) && job[p] != Jobs.None && job.Values.Count(j => j == job[p]) > 1)
                .OrderByDescending(p => job.Values.Count(j => j == job[p])).FirstOrDefault();
            if (spare != null) Give(spare, role);
        }
        return changes;
    }

    /// <summary>Days before a main job may change again: a quarter of the game's year (decision 176).</summary>
    public const double JobLockDays = 27;

    /// <summary>
    /// Pinned jobs never change. Otherwise a job changes at most once a season, unless it's empty, or someone
    /// was lost since it was set (to fill the gap).
    /// </summary>
    public static bool CanChangeJob(NpcData p, TownView v) =>
        !p.JobPinned && (p.Job == Jobs.None || v.Today - p.JobSetDay >= JobLockDays || v.LastLossDay > p.JobSetDay);

    private static string Article(string word) => ("aeiou".Contains(word[0]) ? "an " : "a ") + word;
}
