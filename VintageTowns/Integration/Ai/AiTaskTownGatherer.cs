using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// The gatherer's day: walk to the nearest thing worth gathering in the town's gathering areas
/// (ripe berries, reeds, mushrooms, loose sticks/stones/flint, items lying around), gather it,
/// and bring full loads (or the last one) to storage.
/// </summary>
public class AiTaskTownGatherer : AiTaskTownBase
{
    public const string Code = "vintagetowns-gatherer";

    private enum Step { Deliver, Gather }

    private readonly double bedtimeHour, wakeHour;
    private readonly float workSeconds;
    private readonly string workAnimation;

    private Step step;
    private BlockCoord target;
    private GatherTarget? goal;
    private bool working;
    private float workTime;
    private List<string> workAnims = new();

    public AiTaskTownGatherer(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
        workSeconds = taskConfig["workSeconds"].AsFloat(1.2f);
        workAnimation = taskConfig["workAnimation"].AsString("hit");
    }

    private EntityTownsperson? Person => entity as EntityTownsperson;

    private ItemSlot HandOrDummy => Person?.RightHandItemSlot ?? new DummySlot();

    private bool Doing(string activity, bool result)
    {
        if (Person != null) Person.Activity = activity;
        return Why(activity, result);
    }

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        var m = Membership();
        if (m == null) return Why("not linked to a town");
        var (town, npc) = m.Value;
        if (JobToday(npc) != Jobs.Gatherer) return Why("not a gatherer");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        pace = PaceOf(npc);

        var mod = Mod;
        var tp = Person;
        if (mod?.Gathering == null || tp?.Carry == null) return Why("not ready");
        if (!mod.SelfCheck.IsAvailable("gatherer")) return Doing("can't work: gathering is disabled (see /vt selfcheck)", false);
        if (Needs.IsSleepTime(world.Calendar.HourOfDay, bedtimeHour, wakeHour)) return Doing("done working for the day", false);

        var from = entity.Pos.XYZ;
        bool full = tp.Carry.All(s => !s.Empty);
        string reason = "bag is full";
        bool foodFirst = npc.DutyNeed == "food" && npc.DutyDay == (int)world.Calendar.TotalDays;   // food is today's need: gather food, nothing else
        goal = full ? null : mod.Gathering.Find(town, npc.Id, entity, HandOrDummy, out reason, foodFirst);

        var carried = tp.Carry.FirstOrDefault(s => !s.Empty);
        if (carried != null && goal == null)
        {
            var dest = TownStorage.FindNearestWithRoomFor(world, town, from, carried);
            if (dest == null) return Doing("carrying what it gathered, but town storage is full", false);
            step = Step.Deliver;
            target = dest.Value;
            return Doing($"bringing what it gathered to storage at {target}", true);
        }
        if (goal == null) return Doing(reason, false);

        step = Step.Gather;
        target = new BlockCoord(goal.Pos.X, goal.Pos.Y, goal.Pos.Z);
        return Doing("going to gather " + goal, true);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        WalkTo(target, 1.6f);
    }

    private bool Arrived(double within) =>
        reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    public override bool ContinueExecute(float dt)
    {
        var tp = Person;
        var npcId = Membership()?.npc.Id;
        if (failed || tp?.Carry == null)
        {
            if (goal != null && npcId != null) Mod?.Gathering?.Release(goal, npcId);
            return false;
        }

        if (step == Step.Deliver)
        {
            if (!Arrived(2.5)) return true;
            int moved = TownStorage.Deposit(world, target, tp.Carry);
            tp.SaveCarry();
            Doing($"delivered {moved} item(s) to storage at {target}", false);
            return false;
        }

        if (goal == null) return false;
        if (!working)
        {
            if (!Arrived(2.2)) return true;
            pathTraverser.Stop();
            if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
            workAnims = AnimationUtil.Start(entity, workAnimation);
            working = true;
            double dx = goal.Pos.X + 0.5 - entity.Pos.X, dz = goal.Pos.Z + 0.5 - entity.Pos.Z;
            entity.Pos.Yaw = (float)Math.Atan2(dx, dz);
        }

        workTime += dt * pace;
        if (workTime < workSeconds) return true;

        Doing(Gather(tp, goal), false);
        if (npcId != null) Mod?.Gathering?.Release(goal, npcId);
        tp.SaveCarry();
        return false;
    }

    private string Gather(EntityTownsperson tp, GatherTarget g)
    {
        var ba = world.BlockAccessor;
        long since = world.ElapsedMilliseconds;
        var around = new Vec3d(g.Pos.X + 0.5, g.Pos.Y + 0.5, g.Pos.Z + 0.5);
        if (!Mod!.Gathering!.IsStillThere(g, entity, HandOrDummy)) return "it was already gone";

        switch (g.Kind)
        {
            case GatherKind.Berries:
                try
                {
                    GatherFinder.HarvestBerries(world, ba, g.Pos);
                }
                catch (Exception e)
                {
                    entity.Api.Logger.Warning("[VintageTowns] Berry harvest failed at {0}: {1}", g.Pos, e.Message);
                    return "couldn't pick the berries";
                }
                break;

            case GatherKind.Reeds:
            {
                var reeds = ba.GetBlock(g.Pos);
                var cut = world.GetBlock(reeds.CodeWithVariant("state", "harvested"));
                ba.BreakBlock(g.Pos, null, 1f);
                if (cut != null && ba.GetBlock(g.Pos).Id == 0) ba.SetBlock(cut.BlockId, g.Pos); // the root stays and regrows
                break;
            }

            case GatherKind.Mushroom:
            case GatherKind.Loose:
                ba.BreakBlock(g.Pos, null, 1f);
                break;

            case GatherKind.Item:
                since = 0;
                break;
        }

        int got = TownStorage.PickUp(world, tp.Carry!, g.Kind == GatherKind.Item ? entity.Pos.XYZ : around, 3, 3, since);
        Mod.Gathering.Invalidate(Membership()!.Value.town);
        return $"gathered {g} ({got} item(s))";
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        working = false;
        base.FinishExecute(cancelled);
    }
}
