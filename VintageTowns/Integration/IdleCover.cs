using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Planning;

namespace VintageTowns.Integration;

/// <summary>
/// Idle workers help out (decision 401): a farmer with nothing to do in the fields, a woodcutter with no tree to fell and so on take up
/// the town's most urgent other work for a couple of minutes, then look at their own work again. Work that is also idle is skipped; when
/// everything is idle they wait a minute. This is on top of the planner's duties and never saved: it only decides what a person does
/// right now.
/// </summary>
public class IdleCover
{
    private const long CoverMs = 120_000, WaitMs = 60_000;

    private class Entry
    {
        public string Job = "";
        public long Until;
        public readonly HashSet<string> Tried = new();
    }

    private readonly VintageTownsModSystem mod;
    private readonly Dictionary<string, Entry> entries = new();

    public IdleCover(VintageTownsModSystem mod) => this.mod = mod;

    private long Now => mod.ServerApi!.World.ElapsedMilliseconds;

    /// <summary>The job this person covers right now instead of their own, or null.</summary>
    public string? Override(string npcId) =>
        entries.TryGetValue(npcId, out var e) && Now < e.Until ? (e.Job == "" ? Jobs.None : e.Job) : null;

    /// <summary>The work this person was doing found nothing to do. Picks other work for them; returns what they'll do, or "" for waiting.</summary>
    public string Idle(TownData town, NpcData npc, string currentJob, System.Func<string, bool> canDo)
    {
        if (!mod.Config.PlannerAssignsJobs) return "";
        long now = Now;
        if (!entries.TryGetValue(npc.Id, out var e) || now >= e.Until) entries[npc.Id] = e = new Entry();
        else if (e.Job == "") return "";   // already waiting
        e.Tried.Add(currentJob);
        e.Tried.Add(npc.Job);

        var order = Candidates(town);
        if (mod.Roofer(town, npc)) order.Insert(0, Jobs.Gatherer);   // the builder's own roof comes before other help (decision 551)
        string next = order.FirstOrDefault(j => !e.Tried.Contains(j) && canDo(j)) ?? "";
        e.Job = next;
        e.Until = now + (next == "" ? WaitMs : CoverMs);
        mod.Reservations.ReleaseAll(npc.Id);
        if (next != "")
            mod.ServerApi!.Logger.Notification("[VintageTowns] {0}: {1} ({2}) has nothing to do as {3}, helps as {4}", town.Name, npc.Name, Jobs.Describe(npc.Job), currentJob, next);
        return next;
    }

    /// <summary>Other work in the order the town needs it: carrying goods to the building pile and digging, cutting and felling for what it still lacks, the answers to the most urgent needs, road laying, then gathering.</summary>
    private List<string> Candidates(TownData town)
    {
        var jobs = new List<string>();
        if (StorageStacks.NextToTidy(mod.ServerApi!.World, town, new Vintagestory.API.MathTools.Vec3d(town.Center.X, town.Center.Y, town.Center.Z)) != null) jobs.Add(Jobs.Gatherer);   // chests to be emptied into storage areas
        if (ChestSorter.Next(mod.ServerApi!.World, town, new Vintagestory.API.MathTools.Vec3d(town.Center.X, town.Center.Y, town.Center.Z)) != null) jobs.Add(Jobs.Gatherer);   // chests to be tidied (decision 430)
        if (WaterWork.Next(mod.ServerApi!.World.BlockAccessor, town) != null && WaterWork.HasVessels(mod.ServerApi!.World, town)) jobs.Add(Jobs.Farmer);   // water to be carried (decision 433)
        if (mod.Piles?.HasHaul(town) == true) jobs.Add(Jobs.Gatherer);   // goods waiting to be carried to the building pile (decision 405): anyone idle hauls
        if (mod.Piles?.WantsRaw(town, "game:soil") == true) jobs.Add(Jobs.Digger);
        if (mod.Piles?.WantsRaw(town, "game:drygrass") == true) jobs.Add(Jobs.Gatherer);
        if (mod.Piles?.WantsRaw(town, "game:log") == true) jobs.Add(Jobs.Woodcutter);
        if (mod.Books?.View(town) is { } view)
            foreach (var need in Adviser.Needs(view).OrderByDescending(n => n.Urgency).Where(n => n.Urgency > 0.2))
                jobs.Add(Helping.HelperWork(need.Code));
        if (mod.Roads?.HasWork(town) == true) jobs.Add(Jobs.Digger);
        jobs.Add(Jobs.Gatherer);
        jobs.Add(Jobs.Woodcutter);
        return jobs.Distinct().ToList();
    }
}
