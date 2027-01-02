using System.Linq;
using VintageTowns.Integration.Crafting;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Planning;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// Shared plumbing for town AI tasks: finding the NPC's town data and walking to a block.
/// </summary>
public abstract class AiTaskTownBase : AiTaskBase
{
    protected readonly float moveSpeed;

    protected bool reached;
    protected bool failed;

    protected AiTaskTownBase(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        moveSpeed = taskConfig["movespeed"].AsFloat(0.012f);
    }

    protected VintageTownsModSystem? Mod => entity.Api.ModLoader.GetModSystem<VintageTownsModSystem>();

    private long askAgainMs;
    /// <summary>
    /// The game puts the question to every task of every person on every tick, and answering can mean looking through every chest in
    /// town (the load test, decision 269). After a "no" it is not asked again for about this long.
    /// </summary>
    private const int AskEveryMs = 900, AskSpreadMs = 200;

    public sealed override bool ShouldExecute()
    {
        long now = entity.World.ElapsedMilliseconds;
        if (now < askAgainMs) return false;
        if (!Urgent && entity is EntityTownsperson { TalkingUntilMs: var listening } && now < listening) return false;
        if (!Urgent && MidJob(now) || !OnTheRoad && Membership()?.npc.Away == true) { askAgainMs = now + AskEveryMs; return false; }
        if (Wants()) { startedMs = now; return true; }
        askAgainMs = now + AskEveryMs + entity.World.Rand.Next(AskSpreadMs);
        return false;
    }

    /// <summary>Food, sleep and someone down can break into another job; everything else waits for it to end.</summary>
    protected virtual bool Urgent => false;

    /// <summary>Whether this job can be put down to speak with someone.</summary>
    public bool Interruptible => !Urgent;

    /// <summary>
    /// A job just begun can still give way to one ranked above it, so the ranking holds when somebody comes free; once it is
    /// under way nothing ordinary is asked until it ends or fails. Strolling and play give way at any time.
    /// </summary>
    private const int SettlingMs = 2000;
    private long startedMs;

    private bool MidJob(long now)
    {
        if (entity.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager is not { } manager) return false;
        foreach (var task in manager.ActiveTasksBySlot)
            if (task is AiTaskTownBase other && other != this && other is not (AiTaskTownStroll or AiTaskTownPlay)) return now - other.startedMs > SettlingMs;
        return false;
    }

    /// <summary>
    /// Someone on a trip knows nothing of the work back home: only the trip itself and their own food, sleep and wounds are
    /// asked after.
    /// </summary>
    protected virtual bool OnTheRoad => false;

    /// <summary>Whether there is something for this task to do now.</summary>
    protected abstract bool Wants();

    /// <summary>Logs only when AI debugging is on (VintageTownsModSystem.DebugAi).</summary>
    protected void DebugLog(string message)
    {
        if (Mod?.DebugAi == true)
        {
            entity.Api.Logger.Notification("[VintageTowns AI] {0} #{1} {2}: {3}",
                GetType().Name, entity.EntityId, entity.GetName(), message);
        }
    }

    /// <summary>The town and NPC data for this entity, or null if it isn't linked to a town.</summary>
    protected (TownData town, NpcData npc)? Membership()
    {
        if (entity is not EntityTownsperson tp || tp.TownId == "") return null;
        return Mod?.Towns.FindNpc(tp.TownId, tp.NpcId);
    }

    /// <summary>
    /// Whether this person is staying home today (low spirits). False when the planner is off, and for
    /// everyone while food is short (docs/MORALE.md: in an emergency everyone rallies).
    /// </summary>
    protected bool TakingDayOff(TownData town, NpcData npc) =>
        Mod?.Config.PlannerAssignsJobs == true && Morale.IsOff(npc, (int)world.Calendar.TotalDays, town.Rallying);

    /// <summary>
    /// The work this person does today: their main job, or the job the planner has them helping with. Their own job
    /// when the planner is off.
    /// </summary>
    protected string JobToday(NpcData npc)
    {
        if (npc.OnTrial) return npc.Job;   // nothing but their own work, whatever else wants doing (decision 569)
        if (Mod?.Piles?.HasClaim(npc.Id) == true) return Jobs.Gatherer;       // a load for the pile is put down first
        if (npc.Away) return Jobs.Explores(npc.Job) ? npc.Job : Jobs.Scout;   // a trip is finished, or at least walked home, first
        // One of a pair going after a marked danger hunts, whatever their own job is (decision 513)
        if (Membership() is { } h && HunterWork.Party(world, h.town).Any(n => n.Id == npc.Id)) return Jobs.Hunter;
        if (Jobs.Explores(npc.Job))
        {
            // No trip today: just home, or too late to set out. The town's food does not keep them in (decision 453). They work around town instead (decision 439)
            if (npc.SendOut) return npc.Job;
            bool stayIn = npc.BackOnDayPlusOne == (int)world.Calendar.TotalDays + 1
                || world.Calendar.HourOfDay >= 14;
            return stayIn ? (Mod?.Config.PlannerAssignsJobs == true ? Mod.Cover?.Override(npc.Id) : null) ?? Jobs.Gatherer : npc.Job;
        }
        bool planned = Mod?.Config.PlannerAssignsJobs == true;
        // A builder builds whenever there is building; otherwise lends a hand (decision 438)
        if (npc.Job == Jobs.Builder)
            return (planned ? Mod!.Cover?.Override(npc.Id) : null) ?? Building(npc) ?? Jobs.Gatherer;
        if (planned && Mod!.Cover?.Override(npc.Id) is { } cover) return cover;
        if (Building(npc) is { } building) return building;
        return planned ? Helping.JobToday(npc, (int)world.Calendar.TotalDays) : npc.Job;
    }

    /// <summary>What this person does on the building site today, or null when they are not one of its builders.</summary>
    private string? Building(NpcData npc)
    {
        // The builder of a staked site, unless the town is short of food (decision 409)
        if (Membership() is not { } m || Mod?.SiteWork?.IsBuilder(m.town, npc) != true) return null;
        // Short food holds building up, but a roof still goes on while there are two days in store (decisions 409 and 551)
        if (m.town.Rallying && !Mod.Roofer(m.town, npc)) return null;
        if (Mod.BuilderCuts(m.town, npc)) return Jobs.Gatherer;   // out of thatch: cut some
        // Trees on the site come down first, by whoever is building it, if there is an axe to do it with
        return Mod.SiteWork.TreesInTheWay(m.town).Count > 0 && HasToolFor(m.town, Jobs.Woodcutter) ? Jobs.Woodcutter : Jobs.Builder;
    }

    /// <summary>Idle people are only sent to a job that needs a tool when one is free for them: in storage, or already on them.</summary>
    private bool HasToolFor(TownData town, string job)
    {
        string? tool = job == Jobs.Woodcutter ? "axe" : job == Jobs.Digger ? "shovel" : job == Jobs.Hunter ? "weapon" : job == Jobs.Guard ? "spear" : null;
        if (tool == null || entity is not EntityTownsperson tp) return true;
        if (TownCrafting.IsTool(tp.RightHandItemSlot?.Itemstack, tool) || tp.Carry?.Any(s => TownCrafting.IsTool(s.Itemstack, tool)) == true) return true;
        return TownStorage.FindNearest(entity.World, town, entity.Pos.XYZ, s => TownCrafting.IsTool(s, tool)) != null;
    }

    /// <summary>The person's own work found nothing to do: other work takes over for a while (decision 401). Returns the reason, for the log.</summary>
    protected string NoWork(string reason, string myJob)
    {
        if (Membership() is { } m && Mod?.Cover?.Idle(m.town, m.npc, myJob, job => HasToolFor(m.town, job)) is { Length: > 0 } cover)
            return reason + $"; helping as {cover}";
        return reason;
    }

    /// <summary>
    /// Work speed from mood: 0.8 when miserable to 1.1 when joyful; 1 when the planner is off. Helping with work that
    /// isn't their own (anything but gathering) is slower.
    /// </summary>
    protected float PaceOf(NpcData npc)
    {
        // Cold slows whoever has no warm coat (decision 579)
        float cold = Tailoring.Pace(world.Calendar.GetSeason(entity.Pos.AsBlockPos) == EnumSeason.Winter, npc);
        if (Mod?.Config.PlannerAssignsJobs != true) return cold;
        float mood = npc.Steadiness > 0 ? (float)Moods.WorkSpeed(npc.Mood) : 1f;
        string today = JobToday(npc);
        return cold * (today != npc.Job && today != Jobs.Gatherer && today != Jobs.Builder ? mood * (float)Helping.HelperPace : mood);
    }

    /// <summary>Set when a task decides to run; multiplies the time that passes for work timers.</summary>
    protected float pace = 1f;

    /// <summary>More than 1 while in a hurry, as after wounded game.</summary>
    protected float hurry = 1f;

    private string lastWhy = "";
    private bool lastResult;

    private void Failing(string reason)
    {
        if (Mod is { } mod && Membership() is { } m && mod.Stalls.Repeating(m.npc.Id, reason, entity.World.ElapsedMilliseconds / 1000.0))
            mod.Repeated(m.town, $"{m.npc.Name} ({m.npc.Job}) keeps failing, at {entity.Pos.AsBlockPos}: {reason}");
    }

    /// <summary>After a failed walk, don't retry until this time (ms), so a blocked NPC doesn't spin.</summary>
    protected long retryAfterMs;
    protected const int RetryDelayMs = 30_000;

    protected bool WaitingToRetry => entity.World.ElapsedMilliseconds < retryAfterMs;

    /// <summary>Returns <paramref name="result"/>, logging the reason when it changes (debug only).</summary>
    protected bool Why(string reason, bool result = false)
    {
        if (!result && StallWatch.Worth(reason) && Mod is { } watch && Membership() is { } held) watch.Complaint(held.town, held.npc.Name, held.npc.Job, reason);
        // Something started and then failing, over and over, is told once with what stopped it (decision 591)
        if (!result && lastResult && StallWatch.Worth(reason)) Failing(reason);
        lastResult = result;
        if (reason != lastWhy)
        {
            lastWhy = reason;
            DebugLog("should execute = " + result + ": " + reason);
        }
        return result;
    }

    /// <summary>The walking speed for this person: the task's base speed, the town's speed setting and their own pace (decision 396).</summary>
    protected float WalkSpeed()
    {
        var mod = Mod;
        double factor = mod?.Config.WalkSpeedFactor ?? 1;
        double own = Membership() is { } m ? Needs.WalkPace(m.npc.Id, mod?.Config.WalkSpeedVariety ?? 0) : 1;
        return (float)(moveSpeed * factor * own * hurry);
    }

    /// <summary>They have a chest by their bed, so there is no evening trip to storage (decision 507).</summary>
    protected bool KeepsOvernight => Membership() is { } m && BedChests.Usable(entity.World, m.npc);

    /// <summary>Somewhere to stand at or near this column; null when it is not loaded or there is nowhere.</summary>
    protected BlockCoord? Ground(int x, int z)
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

    protected void WalkTo(BlockCoord target, float targetDistance)
    {
        float speed = WalkSpeed();
        reached = false;
        failed = false;
        // What is in the cellar is handed in and out at the hatch
        System.Action? atHatch = null;
        if (Membership() is { } home && CellarWork.Inside(home.town, target) && entity.Api is Vintagestory.API.Server.ICoreServerAPI server)
        {
            target = CellarWork.Beside(entity.World.BlockAccessor, home.town);
            targetDistance = 1f;
            atHatch = () => CellarWork.Open(server, home.town);
        }
        if (Mod?.Config.OwnPathfinder == true && Mod.Walkers is { } walkers && entity is EntityAgent agent)
        {
            // Our own walker: it needs a place to stand, so ask for any spot within reach of the target (a chest is not stood in)
            int reach = targetDistance < 0.5f ? 0 : System.Math.Max(1, (int)System.Math.Round(targetDistance));   // under half a block: that very spot
            bool ok = walkers.Start(agent, target, reach, speed,
                () => { reached = true; atHatch?.Invoke(); DebugLog("reached " + target); },
                () => { failed = true; DebugLog("stuck going to " + target); },
                out string why);
            if (!ok)
            {
                failed = true;
                Failing($"cannot walk to {target}: {why}");
                var at = new BlockPos(target.X, target.Y, target.Z);
                TownStorage.CannotReach(world, target);   // an empty spot for a new pile counts too
                DebugLog($"no path to {target} ({world.BlockAccessor.GetBlock(at).Code?.Path}): {why}");
            }
            return;
        }
        var targetPos = new Vec3d(target.X + 0.5, target.Y, target.Z + 0.5);
        bool started = pathTraverser.NavigateTo_Async(targetPos, speed, targetDistance,
            () => { reached = true; atHatch?.Invoke(); DebugLog("reached " + target); },
            () => { failed = true; DebugLog("stuck going to " + target); },
            () => { failed = true; DebugLog("no path to " + target); },
            999, 1, null);
        DebugLog($"walking to {target} (started={started})");
    }

    public override void FinishExecute(bool cancelled)
    {
        if (failed) retryAfterMs = entity.World.ElapsedMilliseconds + RetryDelayMs;
        Mod?.Walkers?.Cancel(entity);
        pathTraverser.Stop();
        base.FinishExecute(cancelled);
    }
}
