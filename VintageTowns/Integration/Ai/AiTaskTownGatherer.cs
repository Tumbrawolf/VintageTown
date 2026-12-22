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

    private enum Step { Deliver, Gather, FetchCutter }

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
        goal = full ? null : mod.Gathering.Find(town, npc.Id, entity, HandOrDummy, out reason, foodFirst, () => GrassAllowed(town, tp, from));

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

        if (goal.Kind == GatherKind.Grass && !GatherFinder.IsCutter(HandOrDummy.Itemstack))
        {
            var cutter = TownStorage.FindNearest(world, town, from, s => GatherFinder.IsCutter(s));
            Mod.Gathering.Release(goal, npc.Id);
            goal = null;
            if (cutter == null) return Doing("needs a knife or scythe from storage to cut grass, but there is none", false);
            step = Step.FetchCutter;
            target = cutter.Value.storage;
            return Doing($"fetching a knife from storage at {target}", true);
        }

        step = Step.Gather;
        target = new BlockCoord(goal.Pos.X, goal.Pos.Y, goal.Pos.Z);
        return Doing("going to gather " + goal, true);
    }

    /// <summary>Cut grass only with a knife or scythe at hand, and only while the town's store of dry grass is under its cap.</summary>
    private bool GrassAllowed(TownData town, EntityTownsperson tp, Vec3d from)
    {
        bool cutter = GatherFinder.IsCutter(HandOrDummy.Itemstack) || tp.Carry!.Any(s => GatherFinder.IsCutter(s.Itemstack))
                      || TownStorage.FindNearest(world, town, from, s => GatherFinder.IsCutter(s)) != null;
        if (!cutter) return false;
        int dry = 0;
        foreach (var storage in town.Storage)
            if (TownStorage.Inventory(world, storage) is { } inv)
                foreach (var slot in inv)
                    if (slot.Itemstack?.Collectible?.Code?.Path == "drygrass") dry += slot.StackSize;
        return dry < GatherFinder.DryGrassCap;
    }

    private void TakeCutter(EntityTownsperson tp)
    {
        var hand = tp.RightHandItemSlot;
        var inv = TownStorage.Inventory(world, target);
        if (hand == null || inv == null || GatherFinder.IsCutter(hand.Itemstack)) return;
        var slot = inv.FirstOrDefault(s => GatherFinder.IsCutter(s.Itemstack));
        if (slot == null) return;
        if (!hand.Empty) TownStorage.GiveOrDrop(world, tp.Carry!, hand.TakeOutWhole(), entity.Pos.XYZ);
        hand.Itemstack = slot.TakeOutWhole();
        slot.MarkDirty();
        hand.MarkDirty();
        tp.SaveCarry();
        Doing("took a knife from storage", false);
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

        if (step == Step.FetchCutter)
        {
            if (!Arrived(2.5)) return true;
            TakeCutter(tp);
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

            case GatherKind.Grass:
            {
                var hand = HandOrDummy;
                if (!GatherFinder.IsCutter(hand.Itemstack)) return "had no knife in hand; skipped the grass";
                GatherFinder.CutGrass(world, ba, g.Pos);
                hand.Itemstack?.Collectible.DamageItem(world, entity, hand, 1, true);
                hand.MarkDirty();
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

        // An item is taken from where it lies, not from where the gatherer stands: it may be a few blocks in, among bushes
        var itemEntity = g.Kind == GatherKind.Item ? world.GetEntityById(g.EntityId) : null;
        var centre = g.Kind == GatherKind.Item ? itemEntity?.Pos.XYZ ?? entity.Pos.XYZ : around;
        int got = TownStorage.PickUp(world, tp.Carry!, centre, g.Kind == GatherKind.Item ? 1.5f : 3f, g.Kind == GatherKind.Item ? 2f : 3f, since);
        Mod.Gathering.Invalidate(Membership()!.Value.town);
        if (g.Kind == GatherKind.Item && got == 0)
        {
            // It could not be picked up: say why in the log, and leave it alone for a while rather than trying again every second
            string what = itemEntity is EntityItem ei ? $"{ei.Itemstack?.StackSize}x {ei.Itemstack?.Collectible?.Code}" : "gone";
            string bag = string.Join(", ", tp.Carry!.Where(s => !s.Empty).Select(s => $"{s.StackSize}x {s.Itemstack.Collectible.Code}"));
            double dist = itemEntity == null ? -1 : itemEntity.Pos.XYZ.DistanceTo(entity.Pos.XYZ);
            entity.Api.Logger.Notification("[VintageTowns] {0} could not pick up {1} at {2} (item {3}, {4:0.0} blocks away; bag: {5}). Leaving it for 5 minutes.",
                entity.GetName(), g, g.Pos, what, dist, bag.Length == 0 ? "empty" : bag);
            Mod.Gathering.Shun(g, 300_000);
            return $"could not pick up {what}; leaving it alone";
        }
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
