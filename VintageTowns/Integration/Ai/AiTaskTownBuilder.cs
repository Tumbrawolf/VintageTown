using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// The builder's day (decision 409, first part): level the staked site and lay its floor, with packed earth taken from the pile or the
/// chests, packed on the spot from soil when there is none (decision 403).
/// </summary>
public class AiTaskTownBuilder : AiTaskTownBase
{
    public const string Code = "vintagetowns-builder";
    private const int EarthCarried = 24;

    private enum Step { Deliver, FetchEarth, FetchSoil, Pack, Lay }

    private readonly double bedtimeHour, wakeHour;
    private bool WindingDown => Needs.IsSleepTime((world.Calendar.HourOfDay + 1.0) % 24.0, bedtimeHour, wakeHour);
    private readonly float workSeconds;
    private readonly string workAnimation;

    private Step step;
    private BlockCoord target;
    private FloorCell? cell;
    private bool working;
    private float workTime;
    private List<string> workAnims = new();

    public AiTaskTownBuilder(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
        workSeconds = taskConfig["workSeconds"].AsFloat(2f);
        workAnimation = taskConfig["workAnimation"].AsString("hit");
    }

    private EntityTownsperson? Person => entity as EntityTownsperson;
    private static Recipe PackRecipe => Recipes.Find("packeddirt")!;
    private static bool IsPackable(ItemStack? s) => s?.Collectible?.Code is { } c && PackRecipe.Inputs[0].Matches(c.ToString());

    private bool Doing(string activity, bool result)
    {
        if (Person != null) Person.Activity = activity;
        return Why(activity, result);
    }

    private bool Go(Step next, BlockCoord to, string activity)
    {
        step = next;
        target = to;
        return Doing(activity, true);
    }

    /// <summary>The pile chest first, then the nearest town chest, holding something that matches.</summary>
    private BlockCoord? Source(TownData town, Vec3d from, System.Func<ItemStack, bool> match)
    {
        if (town.Pile is { } pile && TownStorage.Inventory(world, pile.Chest) is { } inv && inv.Any(s => s.Itemstack != null && match(s.Itemstack)))
            return pile.Chest;
        return TownStorage.FindNearest(world, town, from, match)?.storage;
    }

    private bool Deliver(TownData town, Vec3d from, ItemSlot load)
    {
        if (TownStorage.FindNearestWithRoomFor(world, town, from, load) is not { } shelf) return Doing("carrying soil, but town storage is full", false);
        return Go(Step.Deliver, shelf, $"bringing what it dug to storage at {shelf}");
    }

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (JobToday(npc) != Jobs.Builder) return Why("not a builder");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        pace = PaceOf(npc);
        var tp = Person;
        if (Mod?.SiteWork is not { } site || tp?.Carry == null) return Why("not ready");

        var from = entity.Pos.XYZ;
        if (WindingDown)
        {
            var load = tp.Carry.FirstOrDefault(s => !s.Empty);
            return load != null ? Deliver(town, from, load) : Doing("done working for the day", false);
        }
        var spare = tp.Carry.FirstOrDefault(s => !s.Empty && !RoadWork.IsEarth(s.Itemstack) && !IsPackable(s.Itemstack));
        if (tp.Carry.All(s => !s.Empty) && (spare ?? tp.Carry.FirstOrDefault(s => IsPackable(s.Itemstack))) is { } full) return Deliver(town, from, full);

        int earth = tp.Carry.Where(s => RoadWork.IsEarth(s.Itemstack)).Sum(s => s.StackSize);
        cell = site.Next(town, npc.Id, from, earth);
        if (cell != null) return Go(Step.Lay, new BlockCoord(cell.Pos.X, cell.Pos.Y, cell.Pos.Z), $"going to floor the site at {new BlockCoord(cell.Pos.X, cell.Pos.Y, cell.Pos.Z)}");
        if (!site.HasWork(town)) return spare != null ? Deliver(town, from, spare) : Doing("the floor is laid", false);

        // Out of earth: packed earth that is there, else soil to pack
        if (Source(town, from, RoadWork.IsEarth) is { } packed) return Go(Step.FetchEarth, packed, $"fetching packed earth for the floor at {packed}");
        int soil = tp.Carry.Where(s => IsPackable(s.Itemstack)).Sum(s => s.StackSize);
        if (soil >= PackRecipe.Inputs[0].Quantity && TownCrafting.Ready(tp, PackRecipe))
            return Go(Step.Pack, new BlockCoord((int)Math.Floor(from.X), (int)Math.Floor(from.Y), (int)Math.Floor(from.Z)), "packing earth for the floor");
        if (Source(town, from, IsPackable) is { } dirt) return Go(Step.FetchSoil, dirt, $"fetching soil to pack for the floor at {dirt}");
        if (spare != null) return Deliver(town, from, spare);
        return Doing(NoWork("waiting for soil or packed earth for the floor", Jobs.Builder), false);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        if (step == Step.Pack) { reached = true; failed = false; return; }
        WalkTo(target, 1.6f);
    }

    private bool Arrived(double within) => reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    private void Work()
    {
        if (working) return;
        pathTraverser.Stop();
        if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
        workAnims = AnimationUtil.Start(entity, workAnimation);
        working = true;
    }

    public override bool ContinueExecute(float dt)
    {
        var tp = Person;
        var m = Membership();
        if (failed || tp?.Carry == null || m == null)
        {
            if (cell != null && m != null) Mod?.SiteWork?.Release(cell, m.Value.npc.Id);
            return false;
        }
        var (town, npc) = m.Value;

        switch (step)
        {
            case Step.Deliver:
            {
                if (!Arrived(2.5)) return true;
                int moved = TownStorage.DepositWhereItBelongs(world, town, target, tp.Carry.Where(s => !s.Empty).ToList(), entity.Pos.XYZ);
                tp.SaveCarry();
                Doing($"delivered {moved} item(s) to storage at {target}", false);
                return false;
            }
            case Step.FetchEarth:
            case Step.FetchSoil:
            {
                if (!Arrived(2.5)) return true;
                bool earthRun = step == Step.FetchEarth;
                System.Func<ItemStack, bool> match = earthRun ? RoadWork.IsEarth : IsPackable;
                int have = tp.Carry.Where(s => !s.Empty && match(s.Itemstack)).Sum(s => s.StackSize);
                int got = TownStorage.Take(world, target, tp.Carry, match, Math.Max(0, EarthCarried - have));
                tp.SaveCarry();
                Doing($"took {got} {(earthRun ? "packed earth" : "soil")} for the floor", false);
                return false;
            }
            case Step.Pack:
            {
                Work();
                workTime += dt * pace;
                if (workTime < workSeconds * 1.5f) return true;
                var (_, message) = TownCrafting.Craft(world, tp, PackRecipe);
                tp.SaveCarry();
                Doing(message, false);
                return false;
            }
            default:
            {
                if (cell == null) return false;
                if (!working && !Arrived(2.6)) return true;
                Work();
                workTime += dt * pace;
                if (workTime < workSeconds) return true;
                var dug = new List<ItemStack>();
                bool laid = Mod?.SiteWork?.Lay(town, cell, tp.Carry.Where(s => RoadWork.IsEarth(s.Itemstack)).ToList(), dug, Mod.Digging!.DropsOf) == true;
                foreach (var d in dug) TownStorage.GiveOrDrop(world, tp.Carry, d, entity.Pos.XYZ);
                Mod?.SiteWork?.Release(cell, npc.Id);
                tp.SaveCarry();
                Doing(laid ? "floored a column of the site" : "could not floor that spot; moving on", false);
                return false;
            }
        }
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        working = false;
        base.FinishExecute(cancelled);
    }
}
