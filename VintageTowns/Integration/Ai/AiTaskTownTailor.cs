using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// The tailor's day (decision 579): make up what a coat takes from the town's flax and hides, and put coats on whoever has none.
/// Between coats, run the tanning barrels (decision 603).
/// </summary>
public class AiTaskTownTailor : AiTaskTownBase
{
    public const string Code = "vintagetowns-tailor";

    private enum Step { Deliver, Fetch, Make, Dress, Get, Water, Grind, Barrel, Place }

    private readonly double bedtimeHour, wakeHour;
    private readonly float workSeconds;
    private readonly string workAnimation;
    private bool WindingDown => !KeepsOvernight && Needs.IsSleepTime((world.Calendar.HourOfDay + 0.5) % 24.0, bedtimeHour, wakeHour);

    private Step step;
    private BlockCoord target;
    private Recipe? making;
    private string wearer = "", coat = "";
    private Tanning.Job? job;
    private bool carryingWater;
    private System.Func<ItemStack, bool>? wanted;
    private int wantedCount;
    private bool working;
    private float workTime;
    private List<string> workAnims = new();

    public AiTaskTownTailor(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
        workSeconds = taskConfig["workSeconds"].AsFloat(5f);
        workAnimation = taskConfig["workAnimation"].AsString("hit");
    }

    private EntityTownsperson? Person => entity as EntityTownsperson;

    private bool Doing(string activity, bool result)
    {
        if (Person != null) Person.Activity = activity;
        return Why(activity, result);
    }

    private bool atBench;

    private bool AtBench(BlockCoord bench, Step next, string activity)
    {
        bool go = Go(next, bench, activity);
        atBench = true;
        return go;
    }

    private bool Go(Step next, BlockCoord to, string activity)
    {
        atBench = false;
        step = next;
        target = to;
        return Doing(activity, true);
    }

    private BlockCoord Here() => new((int)Math.Floor(entity.Pos.X), (int)Math.Floor(entity.Pos.Y), (int)Math.Floor(entity.Pos.Z));

    private bool? Deliver(TownData town, IInventory bag)
    {
        var from = entity.Pos.XYZ;
        var first = TownStorage.FirstWithPlace(world, town, from, bag.Where(s => !s.Empty).ToList());
        if (first == null || TownStorage.FindNearestWithRoomFor(world, town, from, first) is not { } shelf) return null;
        return Go(Step.Deliver, shelf, $"bringing what it made to storage at {shelf}");
    }

    /// <summary>The next move toward a recipe: make it or a part of it, fetching first. Null when something cannot be had.</summary>
    private bool? Work(TownData town, EntityTownsperson tp, Recipe recipe)
    {
        if (TownCrafting.Doable(world, town, tp, recipe) is not { } doable) return null;
        if (TownCrafting.Ready(tp, doable))
        {
            making = doable;
            var name = "making " + doable.Name.ToLowerInvariant();
            return CraftHouse.Stand(world, town, tp.NpcId) is { } bench ? AtBench(bench, Step.Make, name + " in the workshop") : Go(Step.Make, Here(), name);
        }
        if (!tp.Carry!.Any(s => s.Empty) || TownCrafting.NextFetch(world, town, tp, doable) is not { } from) return null;
        making = doable;
        return Go(Step.Fetch, from, $"fetching what {doable.Name.ToLowerInvariant()} takes");
    }

    /// <summary>Takes so many of something out of storage into the bag; null when there is none or no room.</summary>
    private bool? Get(TownData town, IInventory bag, System.Func<ItemStack, bool> match, int many, string what)
    {
        if (!bag.Any(s => s.Empty) || TownStorage.FindNearest(world, town, entity.Pos.XYZ, match) is not { } held) return null;
        (wanted, wantedCount) = (match, many);
        return Go(Step.Get, held.storage, $"fetching {what} for the tanning from storage at {held.storage}");
    }

    private static int InBag(IInventory bag, string path) => bag.Where(s => SmithWork.Path(s.Itemstack) == path).Sum(s => s.StackSize);

    /// <summary>The next move in the tanning: a barrel to set up, a job at one, lime to grind or a soaked hide to scrape.</summary>
    private bool? Tannery(TownData town, EntityTownsperson tp)
    {
        var bag = tp.Carry!;
        TanningWork.Sync(world, town);
        if (town.Barrels.Count < Tanning.Barrels)
        {
            // In the workshop it is set down from the middle of the room
            if (InBag(bag, "barrel") > 0 && CraftHouse.BarrelSpot(world, town) != null && CraftHouse.Stand(world, town, tp.NpcId) is { } floor)
                return AtBench(floor, Step.Place, "setting up a tanning barrel in the workshop");
            if (InBag(bag, "barrel") > 0 && ChestMaker.Spot(world, town, indoors: false) is { } spot && spot.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) > 2)
                return Go(Step.Place, Here(), "setting up a tanning barrel");
            if (InBag(bag, "barrel") == 0 && Get(town, bag, s => SmithWork.Path(s) == "barrel", 1, "a barrel") is { } fetch) return fetch;
        }
        var stock = TanningWork.Stock(world, town, bag);
        // With leather enough and everyone in a coat, the raw hides are left for pelts
        if (!Tailoring.Coatless(town).Any() && stock.GetValueOrDefault("leather-normal-plain") >= Tailoring.LeatherWanted)
            foreach (var key in stock.Keys.Where(k => k.StartsWith("hide-raw-")).ToList()) stock.Remove(key);
        job = Tanning.Next(TanningWork.Read(world, town), stock, town.Quern != null);
        // Nothing is fetched for a filling with no water to fill it from: it would only be carried back and forth
        if (job is { Litres: > 0 } && !carryingWater && WaterWork.Source(world, town) == null) job = null;
        if (job != null)
        {
            var next = job;
            if (next.ReagentCount > 0 && InBag(bag, next.Reagent) < (next.Kind == Tanning.Kind.Grind ? 1 : next.ReagentCount))
                return Get(town, bag, s => SmithWork.Path(s) == next.Reagent, next.ReagentCount - InBag(bag, next.Reagent), next.Reagent);
            if (next.Kind == Tanning.Kind.Grind) return Go(Step.Grind, town.Quern!.Value, "going to grind lime for the tanning");
            if (next.SolidCount > 0 && InBag(bag, next.Solid) < next.SolidCount)
                return Get(town, bag, s => SmithWork.Path(s) == next.Solid, next.SolidCount - InBag(bag, next.Solid), next.Solid);
            if (next.Litres > 0 && !carryingWater)
            {
                if (!WaterWork.Enough(bag))
                    return TownStorage.FindNearest(world, town, entity.Pos.XYZ, WaterWork.IsBucket) != null ? Get(town, bag, WaterWork.IsBucket, 1, "a bucket")
                        : Get(town, bag, WaterWork.IsJug, WaterWork.JugsForASource - WaterWork.Jugs(bag), "jugs");
                if (WaterBasins.WaterFor(world, town, Core.Building.Design.CraftHouse.Key) is not { } water) return null;
                return Go(Step.Water, water, "going to fill up with water for the tanning");
            }
            return Go(Step.Barrel, town.Barrels[next.Barrel].At, "going to see to a tanning barrel");
        }
        foreach (var size in Tanning.Sizes)
            if (Work(town, tp, Recipes.Find("scrape-" + size)!) is { } scraping) return scraping;
        return null;
    }

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (JobToday(npc) != Jobs.Tailor) return Why("not a tailor");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        if (Person is not { Carry: { } bag } tp) return Why("not ready");
        pace = PaceOf(npc);
        if (WindingDown) return Deliver(town, bag) ?? Doing("done working for the day", false);

        var cold = Tailoring.Coatless(town).Select(n => (npc: n, e: ((IServerWorldAccessor)world).LoadedEntities.GetValueOrDefault(n.EntityId) as EntityTownsperson))
            .Where(x => x.e is { Alive: true } && x.e.Pos.SquareDistanceTo(town.Center.X, x.e.Pos.Y, town.Center.Z) <= 40 * 40).OrderBy(x => x.e!.Pos.SquareDistanceTo(entity.Pos.XYZ)).FirstOrDefault();
        if (cold.e != null)
        {
            foreach (var kind in Tailoring.Coats)
                if (TownCrafting.Ready(tp, Recipes.Find("coat-" + kind)!))
                {
                    (wearer, coat) = (cold.npc.Id, kind);
                    var at = cold.e.Pos.AsBlockPos;
                    return Go(Step.Dress, new BlockCoord(at.X, at.Y, at.Z), $"going to fit {cold.npc.Name} with a {kind} coat");
                }
            foreach (var kind in Tailoring.Coats)
                if (Work(town, tp, Recipes.Find("coat-" + kind)!) is { } next) return next;
        }
        if (Tannery(town, tp) is { } tanning) return tanning;
        if (Deliver(town, bag) is { } put) return put;
        return Doing(NoWork(cold.e == null ? "everyone has a warm coat" : "waiting for flax or hides to make a coat of", Jobs.Tailor), false);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        WalkTo(target, 1.6f);
    }

    private bool Arrived(double within) => reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    public override bool ContinueExecute(float dt)
    {
        var tp = Person;
        // A workshop that cannot be walked to is left a while, and the work done where they stand
        if (failed && atBench && Membership()?.town is { } away) CraftHouse.CannotReach(world, away);
        if (failed || tp?.Carry == null || Membership()?.town is not { } town) return false;
        var bag = tp.Carry;
        if (!working)
        {
            if (!Arrived(2.6)) return true;
            pathTraverser.Stop();
            if (step == Step.Deliver)
            {
                int moved = TownStorage.DepositWhereItBelongs(world, town, target, bag.Where(s => !s.Empty).ToList(), entity.Pos.XYZ);
                tp.SaveCarry();
                if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                Doing($"delivered {moved} item(s) to storage", false);
                return false;
            }
            if (step == Step.Fetch)
            {
                int got = making == null ? 0 : TownCrafting.FetchInto(world, target, tp, making);
                tp.SaveCarry();
                if (got == 0) retryAfterMs = world.ElapsedMilliseconds + 10_000;
                Doing($"took {got} item(s) from storage", false);
                return false;
            }
            if (step == Step.Get)
            {
                int got = wanted == null ? 0 : TownStorage.Take(world, target, bag, wanted, wantedCount);
                tp.SaveCarry();
                if (got == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                Doing($"took {got} item(s) from storage", false);
                return false;
            }
            if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
            workAnims = AnimationUtil.Start(entity, workAnimation);
            working = true;
        }
        workTime += dt * pace;
        if (workTime < workSeconds) return true;

        if (step == Step.Make)
        {
            if (making != null) Doing(TownCrafting.Craft(world, tp, making).message, false);
        }
        else if (step == Step.Water) { carryingWater = true; Doing("filled up with water", false); }
        else if (step == Step.Place)
        {
            if (TanningWork.Place(world, town, bag, Here())) entity.Api.Logger.Notification("[VintageTowns] {0} set up a tanning barrel", entity.GetName());
            else retryAfterMs = world.ElapsedMilliseconds + 60_000;
        }
        else if (step is Step.Barrel or Step.Grind && job != null)
        {
            string done = step == Step.Grind ? TanningWork.Grind(world, job, bag, entity.Pos.XYZ) : TanningWork.Do(world, town, job, bag, entity.Pos.XYZ);
            if (job.Litres > 0) carryingWater = false;
            entity.Api.Logger.Notification("[VintageTowns] {0} {1}", entity.GetName(), done);
            Doing(done, false);
        }
        else if (step == Step.Dress) Fit(town, tp, bag);
        tp.SaveCarry();
        return false;
    }

    /// <summary>Takes the coat's makings from the bag and puts it on them, if they are still close by.</summary>
    private void Fit(TownData town, EntityTownsperson tp, IInventory bag)
    {
        var npc = town.Npcs.FirstOrDefault(n => n.Id == wearer);
        var recipe = Recipes.Find("coat-" + coat)!;
        if (npc == null || npc.Coat != "" || !TownCrafting.Ready(tp, recipe)) return;
        if (((IServerWorldAccessor)world).LoadedEntities.GetValueOrDefault(npc.EntityId) is not EntityTownsperson them || them.Pos.SquareDistanceTo(entity.Pos.XYZ) > 36)
        {
            Doing($"{npc.Name} had moved on", false);
            return;
        }
        foreach (var need in recipe.Inputs)
        {
            int left = need.Quantity;
            foreach (var slot in bag)
                if (left > 0 && !slot.Empty && need.Matches(TownCrafting.CodeOf(slot.Itemstack!))) { left -= slot.TakeOut(Math.Min(left, slot.StackSize)).StackSize; slot.MarkDirty(); }
        }
        npc.Coat = coat;
        Wardrobe.Wear(them, coat);
        entity.Api.Logger.Notification("[VintageTowns] {0} made {1} a {2} coat", entity.GetName(), npc.Name, coat);
        Doing($"fitted {npc.Name} with a {coat} coat", false);
    }

    public override void FinishExecute(bool cancelled)
    {
        base.FinishExecute(cancelled);
        AnimationUtil.Stop(entity, workAnims);
    }
}
