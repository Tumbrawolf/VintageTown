using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// A scout or prospector's trip: out along one heading in short legs, looking round at the end of each, then back the same way. The
/// town learns what was seen only when they get home (decision 55).
/// </summary>
public class AiTaskTownExplorer : AiTaskTownBase
{
    public const string Code = "vintagetowns-explorer";
    private const int Look = 20, ScoutDepth = 8, ProspectDepth = 30, LegMs = 3 * 60_000;

    private readonly double bedtimeHour, wakeHour;

    // The trip, kept between runs of the task: eating and sleeping interrupt it
    private List<BlockCoord> trail = new();
    private List<(int x, int z)> route = new();
    private readonly List<TownFind> seen = new();
    private int leg, misses, waits;
    private bool homeward;
    private BlockCoord target;
    private long legStarted, restUntil;

    public AiTaskTownExplorer(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsFloat(20);
        wakeHour = taskConfig["wakeHour"].AsFloat(6);
    }

    private bool Away => route.Count > 0;

    public override bool ShouldExecute()
    {
        if (WaitingToRetry || world.ElapsedMilliseconds < restUntil) return false;
        if (Membership() is not { } m) return false;
        var (town, npc) = m;
        string job = JobToday(npc);
        if (!Jobs.Explores(job))
        {
            if (Away) GiveUp(npc.Id);
            return Why("not exploring");
        }
        double hour = world.Calendar.HourOfDay;
        if (Needs.IsSleepTime(hour, bedtimeHour, wakeHour)) return Why("done for the day");
        if (!Away)
        {
            if (hour >= 14 || Needs.IsSleepTime((hour + 6) % 24, bedtimeHour, wakeHour)) return Why("too late in the day to set out");
            route = Exploration.Route(town.Center.X, town.Center.Z, town.Trips++);
            trail = new() { new BlockCoord(town.Center.X, town.Center.Y, town.Center.Z) };
            seen.Clear();
            leg = misses = waits = 0;
            homeward = false;
        }
        // Late in the afternoon, turn for home whatever is left
        if (!homeward && Needs.IsSleepTime((hour + 3) % 24, bedtimeHour, wakeHour)) TurnBack();
        if (!NextTarget(town, npc.Id)) return false;
        return Why($"{(homeward ? "heading home by" : "exploring toward")} {target}", true);
    }

    private void TurnBack()
    {
        homeward = true;
        leg = trail.Count - 2;
    }

    private void GiveUp(string npcId)
    {
        route.Clear();
        seen.Clear();
        Expeditions.Home(npcId);
    }

    /// <summary>Picks the next place to walk to, or reports in when the trip is over.</summary>
    private bool NextTarget(TownData town, string npcId)
    {
        if (!homeward && (leg >= route.Count || misses >= 2 || waits > 20)) TurnBack();
        if (homeward)
        {
            if (leg < 0) { Report(town, npcId); return false; }
            target = trail[leg];
        }
        else
        {
            var (x, z) = route[leg];
            int sideways = misses * 8;   // a second try goes round
            Expeditions.At(npcId, town.Id, (int)entity.Pos.X, (int)entity.Pos.Z, x, z);
            if (world.BlockAccessor.GetChunkAtBlockPos(new BlockPos(x, town.Center.Y, z)) == null)
            {
                // The land ahead is still being loaded: wait for it
                waits++;
                restUntil = world.ElapsedMilliseconds + 5_000;
                return false;
            }
            if (Ground(x + sideways, z - sideways) is not { } spot) { misses++; if (misses < 2) leg++; restUntil = world.ElapsedMilliseconds + 2_000; return false; }
            waits = 0;
            target = spot;
        }
        Expeditions.At(npcId, town.Id, (int)entity.Pos.X, (int)entity.Pos.Z, target.X, target.Z);
        return true;
    }

    /// <summary>Somewhere to stand at or near this column; null when it is not loaded or there is nowhere.</summary>
    private BlockCoord? Ground(int x, int z)
    {
        if (Mod?.Walkers is not { } walkers) return null;
        var ba = world.BlockAccessor;
        for (int r = 0; r <= 3; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                {
                    var p = new BlockPos(x + dx, 1, z + dz);
                    if (ba.GetChunkAtBlockPos(p) == null) return null;
                    int top = ba.GetTerrainMapheightAt(p);
                    for (int y = top + 2; y >= top - 2; y--)
                        if (walkers.Standable(x + dx, y, z + dz)) return new BlockCoord(x + dx, y, z + dz);
                }
        return null;
    }

    public override void StartExecute()
    {
        base.StartExecute();
        legStarted = world.ElapsedMilliseconds;
        WalkTo(target, 2f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (!Away) return false;
        if (failed || world.ElapsedMilliseconds - legStarted > LegMs)
        {
            if (homeward) leg--;                 // skip that point and make for the one before
            else { misses++; if (misses < 2) leg++; }
            return false;
        }
        if (!reached) return true;
        if (homeward) leg--;
        else
        {
            trail.Add(target);
            misses = 0;
            leg++;
            LookRound();
        }
        return false;
    }

    private void LookRound()
    {
        if (Membership() is not { } m) return;
        bool prospecting = JobToday(m.npc) == Jobs.Prospector;
        var ba = world.BlockAccessor;
        var at = entity.Pos.AsBlockPos;
        var here = new Dictionary<string, (BlockCoord pos, int count)>();
        ba.WalkBlocks(new BlockPos(at.X - Look, Math.Max(1, at.Y - (prospecting ? ProspectDepth : ScoutDepth)), at.Z - Look),
            new BlockPos(at.X + Look, at.Y + ScoutDepth, at.Z + Look),
            (block, x, y, z) =>
            {
                if (block.Id == 0 || block.Code?.Path is not { } path) return;
                var kind = prospecting ? Exploration.ProspectorNotes(path) : Exploration.ScoutNotes(path);
                if (kind == null) return;
                here[kind] = here.TryGetValue(kind, out var old) ? (old.pos, old.count + 1) : (new BlockCoord(x, y, z), 1);
            });
        foreach (var (kind, found) in here)
            Exploration.Learn(seen, new TownFind { Kind = kind, Pos = found.pos, Count = found.count, Day = world.Calendar.TotalDays });
        if (!prospecting)
            foreach (var other in Mod?.Towns.Data.Towns.Where(t => t.Id != m.town.Id && Math.Abs(t.Center.X - at.X) <= 48 && Math.Abs(t.Center.Z - at.Z) <= 48) ?? Enumerable.Empty<TownData>())
                Exploration.Learn(seen, new TownFind { Kind = "the town of " + other.Name, Pos = other.Center, Count = 1, Day = world.Calendar.TotalDays });
    }

    private void Report(TownData town, string npcId)
    {
        int fresh = seen.Count(f => Exploration.Learn(town.Finds, f));
        var kinds = seen.Select(f => f.Kind).Distinct().ToList();
        TownRegistry.Record(town, world.Calendar.TotalDays,
            $"{entity.GetName()} came back: " + (kinds.Count == 0 ? "found nothing of note." : $"saw {string.Join(", ", kinds)} ({fresh} new place(s))."));
        world.Logger.Notification("[VintageTowns] {0} is back from exploring with {1} find(s), {2} new", entity.GetName(), seen.Count, fresh);
        GiveUp(npcId);
        restUntil = world.ElapsedMilliseconds + 60_000;
    }
}
