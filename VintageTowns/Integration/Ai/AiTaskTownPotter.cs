using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using VintageTowns.Core;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>The potter's day (decision 515): fetch clay and fuel, make a jug or a storage vessel, and take it to storage.</summary>
public class AiTaskTownPotter : AiTaskTownBase
{
    public const string Code = "vintagetowns-potter";

    private enum Step { Deliver, Fetch, Make }

    private readonly double bedtimeHour, wakeHour;
    private Step step;
    private BlockCoord target;
    private Recipe? making;
    private float workTime;
    private bool working;
    private List<string> workAnims = new();

    public AiTaskTownPotter(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
    }

    private bool Doing(string activity, bool result)
    {
        if (entity is EntityTownsperson p) p.Activity = activity;
        return Why(activity, result);
    }

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (JobToday(npc) != Jobs.Potter) return Why("not a potter");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        if (entity is not EntityTownsperson { Carry: { } bag } tp) return Why("not ready");
        if (Needs.IsSleepTime(world.Calendar.HourOfDay, bedtimeHour, wakeHour)) return Why("asleep hours");
        pace = PaceOf(npc);

        int jugs = HunterWork.Stored(world, town, WaterWork.IsJug), vessels = HunterWork.Stored(world, town, s => ChestMaker.TierOf(s) == StorageTiers.Vessel);
        // A finished pot goes to storage first, or they pile up in the bag uncounted. Otherwise making comes before emptying the
        // bag, or what was fetched would be taken straight back
        bool Pot(ItemStack? s) => WaterWork.IsJug(s) || ChestMaker.TierOf(s) == StorageTiers.Vessel;
        if (bag.Any(s => s.Empty) && !bag.Any(s => Pot(s.Itemstack)))
            foreach (var id in Pottery.Wanted(jugs, vessels))
            {
                if (Recipes.Find(id) is not { } recipe || TownCrafting.Doable(world, town, tp, recipe) is not { } doable || doable.Id != id) continue;
                making = doable;
                if (TownCrafting.Ready(tp, doable))
                {
                    step = Step.Make;
                    return Doing($"making a {doable.Name}", true);
                }
                if (TownCrafting.NextFetch(world, town, tp, doable) is not { } fetch) continue;
                step = Step.Fetch;
                target = fetch;
                return Doing($"fetching clay and fuel from storage at {target}", true);
            }
        if (bag.FirstOrDefault(s => !s.Empty) is { } load && TownStorage.FindNearestWithRoomFor(world, town, entity.Pos.XYZ, load) is { } shelf)
        {
            step = Step.Deliver;
            target = shelf;
            return Doing($"taking pots to storage at {target}", true);
        }
        return Doing(NoWork(jugs >= Pottery.Jugs && vessels >= Pottery.Vessels ? "the town has the pots it needs" : "no clay or fuel to make pots with", Jobs.Potter), false);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        if (step == Step.Make) { reached = true; failed = false; return; }
        WalkTo(target, 1.6f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (failed || entity is not EntityTownsperson { Carry: { } bag } tp) return false;
        if (step == Step.Make)
        {
            if (making == null) return false;
            if (!working)
            {
                pathTraverser.Stop();
                if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
                workAnims = AnimationUtil.Start(entity, "hit");
                working = true;
            }
            workTime += dt * pace;
            if (workTime < 10f) return true;
            var (ok, message) = TownCrafting.Craft(world, tp, making);
            if (!ok) retryAfterMs = world.ElapsedMilliseconds + 30_000;
            else entity.Api.Logger.Notification("[VintageTowns] {0} made a {1}", entity.GetName(), making.Name);
            tp.SaveCarry();
            Doing(message, false);
            return false;
        }
        if (!reached && target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) > 6.25) return true;
        if (step == Step.Fetch)
        {
            int moved = making == null ? 0 : TownCrafting.FetchInto(world, target, tp, making);
            if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
        }
        else
        {
            int moved = Membership()?.town is { } own ? TownStorage.DepositWhereItBelongs(world, own, target, bag, entity.Pos.XYZ) : TownStorage.Deposit(world, target, bag);
            if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 10_000;
            Doing($"delivered {moved} item(s) to storage at {target}", false);
        }
        tp.SaveCarry();
        return false;
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        working = false;
        base.FinishExecute(cancelled);
    }
}
