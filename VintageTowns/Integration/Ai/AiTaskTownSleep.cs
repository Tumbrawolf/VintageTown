using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// At night, walk to the NPC's assigned bed and sleep there until morning.
/// </summary>
public class AiTaskTownSleep : AiTaskTownBase
{
    public const string Code = "vintagetowns-sleep";

    private readonly double bedtimeHour;
    private readonly double wakeHour;
    private readonly string sleepAnimation;

    private BlockCoord bed;
    private bool asleep, camping;
    private List<string> sleepAnims = new();

    public AiTaskTownSleep(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
        sleepAnimation = taskConfig["sleepAnimation"].AsString("sleep");
    }

    private bool IsNight => Needs.IsSleepTime(world.Calendar.HourOfDay, bedtimeHour, wakeHour);

    protected override bool Urgent => true;

    protected override bool OnTheRoad => true;

    protected override bool Wants()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!IsNight) return Why("not bedtime");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        var m = Membership();
        if (m == null) return Why("not linked to a town");
        if (GuardWork.Up(world, m.Value.town, m.Value.npc)) return Why("on watch");
        camping = m.Value.npc.Camping;
        if (camping) return Why("bedtime, camping here", true);
        if (!m.Value.npc.HasBed) return Why("bedtime, but no bed assigned");

        bed = m.Value.npc.Bed;
        var mod = Mod;
        var block = world.BlockAccessor.GetBlock(new BlockPos(bed.X, bed.Y, bed.Z));
        return mod != null && mod.GameIds.IsBlockIn("bedHeads", block)
            ? Why("bedtime, going to bed at " + bed, true)
            : Why($"assigned bed at {bed} is gone ({block?.Code})");
    }

    public override void StartExecute()
    {
        base.StartExecute();
        asleep = false;
        if (!camping) { WalkTo(bed, 1.5f); return; }
        // No bed out here: sleep where they stand, and feel it a little
        reached = true;
        failed = false;
        if (Membership() is { } m)
        {
            int today = (int)world.Calendar.TotalDays;
            if (!m.npc.Memories.Any(x => x.What == "slept rough" && (int)x.Day == today))
                m.npc.Memories.Add(new MoodMemory { Day = today, Effect = -2, What = "slept rough" });
        }
    }

    public override bool ContinueExecute(float dt)
    {
        if (!IsNight) return false;
        // A guard is woken by what comes into the town
        if (Membership() is { npc.Job: Jobs.Guard } g && GuardWork.Up(world, g.town, g.npc)) return false;
        if (asleep) return true;
        if (failed) return false;

        bool close = !camping && bed.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= 2.0 * 2.0;
        if (reached || close)
        {
            FallAsleep();
        }
        return true;
    }

    private void FallAsleep()
    {
        asleep = true;
        pathTraverser.Stop();
        if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
        if (!camping) entity.TeleportToDouble(bed.X + 0.5, bed.Y + 0.6, bed.Z + 0.5);
        sleepAnims = AnimationUtil.Start(entity, sleepAnimation);
        // What they carry is left in their chest for the night (decision 507)
        if (!camping && Membership() is { } m && entity is Entities.EntityTownsperson { Carry: { } carry } tp)
        {
            BedChests.Stash(world, m.npc, carry);
            tp.SaveCarry();
        }
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, sleepAnims);
        sleepAnims.Clear();
        asleep = false;
        if (!IsNight && Membership() is { } m && entity is Entities.EntityTownsperson { Carry: { } carry } tp)
        {
            BedChests.Fetch(world, m.npc, carry);
            tp.SaveCarry();
        }
        base.FinishExecute(cancelled);
    }
}
