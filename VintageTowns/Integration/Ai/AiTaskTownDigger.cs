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
/// The digger's day (decision 389): take a shovel from storage, dig the soil in the town's digging areas a layer at a time
/// (never under their own feet, never beside water, as deep as the soil goes), and take full loads to storage.
/// </summary>
public class AiTaskTownDigger : AiTaskTownBase
{
    public const string Code = "vintagetowns-digger";

    private enum Step { Deliver, Dig, FetchShovel, FetchLadders, FetchEarth, Pave, Clay, FetchTopsoil, Patch, Plot }

    /// <summary>Packed earth the digger carries to lay the road (decision 398).</summary>
    private const int EarthCarried = 64;
    private BlockPos? paveCell, clayAt;
    /// <summary>Clay dug before it is carried home.</summary>
    private const int ClayLoad = 32;
    private static bool IsClay(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("clay-");

    /// <summary>Ladders the digger carries to hang in its pit (decision 395); they are not put back in storage with the soil.</summary>
    private const int LaddersCarried = 18;

    private static IEnumerable<ItemSlot> Deliverable(EntityTownsperson tp, bool keepEarth = false, bool keepLid = false) =>
        tp.Carry!.Where(s => !s.Empty && !DigFinder.IsLadder(s.Itemstack) && !(keepLid && RoadWork.IsLidSoil(s.Itemstack)) && !(keepEarth && (RoadWork.IsEarth(s.Itemstack) || RoadWork.IsStonePath(s.Itemstack) || RoadWork.IsHay(s.Itemstack) || RoadWork.IsDeckLog(s.Itemstack) || RoadWork.IsRammed(s.Itemstack) || PitFence.IsGate(s.Itemstack) || PitFence.IsDoor(s.Itemstack) || PitFence.IsFence(s.Itemstack) || CellarWork.IsHatch(s.Itemstack) || CellarWork.IsContainer(s.Itemstack))));

    private bool spotLadder;
    private bool layingSoil;
    private BlockPos? plotAt;                  // a patch of soil to take, or a place on a raised plot to fill
    private int spotWall = -1;

    private readonly double bedtimeHour, wakeHour;
    private bool WindingDown => !KeepsOvernight && Needs.IsSleepTime((world.Calendar.HourOfDay + 0.5) % 24.0, bedtimeHour, wakeHour);
    private readonly float workSeconds;
    private readonly string workAnimation;

    private Step step;
    private BlockCoord target;
    private BlockPos? spot;
    private bool working;
    private float workTime;
    private List<string> workAnims = new();

    public AiTaskTownDigger(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
        workSeconds = taskConfig["workSeconds"].AsFloat(2f);
        workAnimation = taskConfig["workAnimation"].AsString("hit");
    }

    private EntityTownsperson? Person => entity as EntityTownsperson;
    private ItemSlot Hand => Person?.RightHandItemSlot ?? new DummySlot();

    private bool Doing(string activity, bool result)
    {
        if (Person != null) Person.Activity = activity;
        return Why(activity, result);
    }

    private static bool IsShovel(ItemStack? s) => s?.Collectible?.Tool == EnumTool.Shovel;

    private int SoilInStore(TownData town)
    {
        int soil = 0;
        foreach (var storage in town.Holdings)
            if (TownStorage.Inventory(world, storage) is { } inv)
                foreach (var slot in inv)
                    if (slot.Itemstack?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("soil-")) soil += slot.StackSize;
        return soil;
    }

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        var m = Membership();
        if (m == null) return Why("not linked to a town");
        var (town, npc) = m.Value;
        if (JobToday(npc) != Jobs.Digger) return Why("not a digger");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        pace = PaceOf(npc);

        var mod = Mod;
        var tp = Person;
        if (mod?.Digging == null || tp?.Carry == null) return Why("not ready");

        var from = entity.Pos.XYZ;
        if (WindingDown)
        {
            var leftover = TownStorage.FirstWithPlace(world, town, from, Deliverable(tp));
            if (leftover != null && TownStorage.FindNearestWithRoomFor(world, town, from, leftover) is { } shelf)
            {
                step = Step.Deliver;
                target = shelf;
                return Doing($"emptying its bag for the night at {target}", true);
            }
            return Doing("done working for the day", false);
        }

        bool full = tp.Carry.All(s => !s.Empty);
        bool roadWork = mod.Roads?.HasWork(town) == true && mod.Roads.Join(town, npc.Id);
        // Soil on its way to a raised plot is not taken to storage first, or it goes back and forth
        bool plotWants = town.SoilPlots.Count > 0 && SoilPlotWork.Missing(world, town).Any();
        var carried = TownStorage.FirstWithPlace(world, town, from, Deliverable(tp, roadWork, roadWork && mod.Roads!.Lidding(town)).Where(s => !(plotWants && IsTopsoil(s.Itemstack))));
        bool enough = SoilInStore(town) >= Digging.SoilCap && mod.Piles?.WantsRaw(town, "game:soil") != true;   // the building pile can ask for more

        // 1. Take the load home: when the bag is full, or there is nothing more to dig.
        if (carried != null && (full || enough))
        {
            var dest = TownStorage.FindNearestWithRoomFor(world, town, from, carried);
            if (dest == null) return Doing("carrying soil, but town storage is full", false);
            step = Step.Deliver;
            target = dest.Value;
            return Doing($"bringing soil to storage at {target}", true);
        }
        // Soil to the raised plots comes before the road and the clay: it is the town's food (decision 633)
        if (PlanPlot(town, npc, tp, from, full) is { } plotting) return plotting;
        // Clay for the potter (decision 596): spare diggers put it ahead of the road, a lone one after it
        if (Pottery.PutsClayFirst(town, npc) && PlanClay(town, npc, tp, from, full) is { } first) return first;
        // 1b. Lay the town's road (decision 398): packed earth from the chests, outward from the square
        if (roadWork)
        {
            var material = mod.Roads!.Material(town);
            int earthHave = tp.Carry.Where(s => material(s.Itemstack)).Sum(s => s.StackSize);
            paveCell = earthHave > 0 || mod.Roads!.HasTidy(town) ? mod.Roads!.Next(town, npc.Id, from, earthHave) : null;
            if (paveCell != null)
            {
                step = Step.Pave;
                target = new BlockCoord(paveCell.X, paveCell.Y, paveCell.Z);
                return Doing($"going to lay road at {target}", true);
            }
            // Nothing in hand does the next cell: more of it from storage, if there is any
            if (earthHave < EarthCarried && TownStorage.FindNearest(world, town, from, s => material(s)) is { } earth)
            {
                step = Step.FetchEarth;
                target = earth.storage;
                return Doing($"fetching paving for the road or square from storage at {target}", true);
            }
        }
        if (PlanClay(town, npc, tp, from, full) is { } digging) return digging;
        if (enough) return Doing(NoWork($"the town already holds {Digging.SoilCap} soil", Jobs.Digger), false);

        // 2. A shovel in hand
        if (!IsShovel(Hand.Itemstack))
        {
            var found = TownStorage.FindNearest(world, town, from, IsShovel);
            if (found == null)
            {
                if (carried != null && TownStorage.FindNearestWithRoomFor(world, town, from, carried) is { } home)
                {
                    step = Step.Deliver;
                    target = home;
                    return Doing($"bringing soil to storage at {target}", true);
                }
                return Doing(NoWork("needs a shovel from storage to dig, but there is none (a gatherer can make one: order shovel)", Jobs.Digger), false);
            }
            step = Step.FetchShovel;
            target = found.Value.storage;
            return Doing($"fetching a shovel from storage at {target}", true);
        }

        // 3. Dig
        bool inBag = tp.Carry.Any(s => DigFinder.IsLadder(s.Itemstack));
        var ladderStore = inBag ? null : TownStorage.FindNearest(world, town, from, DigFinder.IsLadder);
        var dig = mod.Digging.Find(town, npc.Id, from, inBag || ladderStore != null, out string reason);
        spot = dig?.Pos;
        if (dig == null)
        {
            // The pit is as deep as it goes without ladders: have some made, if they would open more of it (decision 543)
            if (!inBag && ladderStore == null && mod.CraftOrders.For(town).All(o => o.RecipeId != "ladder")
                && mod.Digging.Find(town, npc.Id, from, true, out _) is { } deeper)
            {
                mod.Digging.Release(deeper.Pos, npc.Id);
                mod.CraftOrders.Add(town, "ladder", 1);
            }
            if (carried != null && TownStorage.FindNearestWithRoomFor(world, town, from, carried) is { } dest)
            {
                step = Step.Deliver;
                target = dest;
                return Doing($"bringing soil to storage at {target}", true);
            }
            return Doing(NoWork(reason, Jobs.Digger), false);
        }
        spotLadder = dig.Ladder;
        spotWall = dig.Wall;
        if (dig.Ladder && !inBag && ladderStore != null)
        {
            // This spot gets a ladder: pick some up first
            mod.Digging.Release(spot!, npc.Id);
            spot = null;
            step = Step.FetchLadders;
            target = ladderStore.Value.storage;
            return Doing($"fetching ladders from storage at {target}", true);
        }
        step = Step.Dig;
        target = new BlockCoord(spot!.X, spot.Y, spot.Z);
        return Doing($"going to dig at {target}", true);
    }

    /// <summary>Digging clay near town, and bringing it home; null when there is none of that to do.</summary>
    private static bool IsTopsoil(ItemStack? s) => s?.Block?.Code is { Domain: "game" } c && c.Path.StartsWith("soil-");

    private const int PlotLoad = 12;

    /// <summary>The next move in filling a raised plot: a load of soil from storage or from patches, then laying it.</summary>
    private bool? PlanPlot(TownData town, NpcData npc, EntityTownsperson tp, Vec3d from, bool full)
    {
        if (town.SoilPlots.Count == 0 || Mod is not { } mod) return null;
        int missing = SoilPlotWork.Missing(world, town).Count();
        if (missing == 0) return null;
        int bagged = tp.Carry!.Where(s => IsTopsoil(s.Itemstack)).Sum(s => s.StackSize);
        // A load is gathered whole and then laid whole: topping up after each block laid would mean a long walk for one more
        if (bagged == 0) layingSoil = false;
        else if (bagged >= Math.Min(PlotLoad, missing) || full) layingSoil = true;
        if (!layingSoil && (!full || bagged > 0))
        {
            if (TownStorage.FindNearest(world, town, from, s => IsTopsoil(s)) is { } heap)
            {
                step = Step.FetchTopsoil;
                target = heap.storage;
                return Doing($"fetching soil for the plots from storage at {target}", true);
            }
            if (SoilPlotWork.NextPatch(world, mod, town, npc.Id, from) is { } patch)
            {
                if (IsShovel(Hand.Itemstack))
                {
                    step = Step.Patch;
                    plotAt = patch.at;
                    target = patch.stand;
                    return Doing($"going to dig a patch of soil at {new BlockCoord(patch.at.X, patch.at.Y, patch.at.Z)}", true);
                }
                SoilPlotWork.Release(mod, patch.at, npc.Id);
                if (TownStorage.FindNearest(world, town, from, IsShovel) is not { } shovel) return null;
                step = Step.FetchShovel;
                target = shovel.storage;
                return Doing($"fetching a shovel from storage at {target}", true);
            }
        }
        if (bagged == 0 || SoilPlotWork.NextPlace(world, mod, town, npc.Id, from) is not { } place) return null;
        step = Step.Plot;
        plotAt = place.at;
        target = place.stand;
        return Doing($"going to lay soil on the plot at {new BlockCoord(place.at.X, place.at.Y, place.at.Z)}", true);
    }

    private string DigPatch(EntityTownsperson tp, BlockPos pos)
    {
        var ba = world.BlockAccessor;
        if (Mod?.Digging is not { } digging || !SoilPlotWork.StillThere(world, pos)) return "that patch of soil is gone; moving on";
        var drops = digging.DropsOf(pos);
        ba.SetBlock(0, pos);
        ba.TriggerNeighbourBlockUpdate(pos);
        var hand = Hand;
        hand.Itemstack?.Collectible.DamageItem(world, entity, hand, 1, true);
        hand.MarkDirty();
        foreach (var drop in drops) TownStorage.GiveOrDrop(world, tp.Carry!, drop, entity.Pos.XYZ);
        return "took a patch of soil";
    }

    private string LayPlot(EntityTownsperson tp, BlockPos pos)
    {
        var ba = world.BlockAccessor;
        var there = ba.GetBlock(pos);
        if (there.Id != 0 && there.Replaceable < 6000 || Mod?.SiteWork?.Occupied(pos) == true)
        {
            SoilPlotWork.Shun(world, pos);   // or the same place is picked again at once
            return "that place on the plot is not free; moving on";
        }
        if (tp.Carry!.FirstOrDefault(s => IsTopsoil(s.Itemstack)) is not { } load) return "had no soil left";
        ba.SetBlock(load.Itemstack!.Block.BlockId, pos);
        ba.TriggerNeighbourBlockUpdate(pos);
        load.TakeOut(1);
        load.MarkDirty();
        return $"laid soil on the plot at {new BlockCoord(pos.X, pos.Y, pos.Z)}";
    }

    private bool? PlanClay(TownData town, NpcData npc, EntityTownsperson tp, Vec3d from, bool full)
    {
        var mod = Mod!;
        int bagged = tp.Carry!.Where(s => IsClay(s.Itemstack)).Sum(s => s.StackSize);
        if (!full && bagged < ClayLoad && ClayDig.Wanted(world, town, HunterWork.Stored(world, town, IsClay) + bagged)
            && ClayDig.Next(world, mod, town, npc.Id, from) is { } next)
        {
            if (IsShovel(Hand.Itemstack))
            {
                step = Step.Clay;
                clayAt = next.at;
                target = next.stand;
                return Doing($"going to dig clay at {new BlockCoord(next.at.X, next.at.Y, next.at.Z)}", true);
            }
            ClayDig.Release(mod, next.at, npc.Id);
            if (TownStorage.FindNearest(world, town, from, IsShovel) is not { } shovel) return null;
            step = Step.FetchShovel;
            target = shovel.storage;
            return Doing($"fetching a shovel from storage at {target}", true);
        }
        if (bagged == 0 || tp.Carry!.FirstOrDefault(s => IsClay(s.Itemstack)) is not { } load
            || TownStorage.FindNearestWithRoomFor(world, town, from, load) is not { } shelf) return null;
        step = Step.Deliver;
        target = shelf;
        return Doing($"bringing clay to storage at {target}", true);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        WalkTo(target, 1.6f);
    }

    /// <summary>Near enough to work on a column: beside it, even when the fill or cut is well above or below.</summary>
    private bool Beside(Vintagestory.API.MathTools.BlockPos p)
    {
        double dx = p.X + 0.5 - entity.Pos.X, dz = p.Z + 0.5 - entity.Pos.Z;
        return (reached || dx * dx + dz * dz <= 2.6 * 2.6) && System.Math.Abs(entity.Pos.Y - p.Y) <= VintageTowns.Core.Building.Grounds.Foundation + 1;
    }

    private bool Arrived(double within) =>
        reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    public override bool ContinueExecute(float dt)
    {
        var tp = Person;
        var npcId = Membership()?.npc.Id;
        if (failed || tp?.Carry == null)
        {
            if (step is Step.Patch or Step.Plot && plotAt != null)
            {
                if (failed) SoilPlotWork.Shun(world, plotAt);
                if (npcId != null && Mod is { } at) SoilPlotWork.Release(at, plotAt, npcId);
            }
            if (spot != null && npcId != null) Mod?.Digging?.Release(spot, npcId);
            if (paveCell != null && npcId != null) Mod?.Roads?.Release(paveCell, npcId);
            if (step == Step.Clay && clayAt != null)
            {
                if (failed) ClayDig.Shun(world, clayAt);
                if (npcId != null && Mod is { } m) ClayDig.Release(m, clayAt, npcId);
            }
            return false;
        }

        if (step == Step.Clay && clayAt != null)
        {
            if (!working)
            {
                if (!Arrived(2.4)) return true;
                pathTraverser.Stop();
                if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
                workAnims = AnimationUtil.Start(entity, workAnimation);
                working = true;
                entity.Pos.Yaw = (float)Math.Atan2(clayAt.X + 0.5 - entity.Pos.X, clayAt.Z + 0.5 - entity.Pos.Z);
            }
            workTime += dt * pace;
            if (workTime < workSeconds) return true;
            Doing(DigClay(tp, clayAt), false);
            if (npcId != null && Mod is { } m) ClayDig.Release(m, clayAt, npcId);
            tp.SaveCarry();
            return false;
        }

        if (step == Step.FetchTopsoil)
        {
            if (!Arrived(2.5)) return true;
            int had = tp.Carry.Where(s => IsTopsoil(s.Itemstack)).Sum(s => s.StackSize);
            int took = TownStorage.Take(world, target, tp.Carry, s => IsTopsoil(s), Math.Max(0, PlotLoad - had));
            tp.SaveCarry();
            if (took == 0) retryAfterMs = entity.World.ElapsedMilliseconds + 10_000;
            Doing($"took {took} soil from storage for the plots", false);
            return false;
        }

        if (step is Step.Patch or Step.Plot && plotAt != null)
        {
            if (!working)
            {
                if (!Arrived(2.4)) return true;
                pathTraverser.Stop();
                if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
                workAnims = AnimationUtil.Start(entity, workAnimation);
                working = true;
                entity.Pos.Yaw = (float)Math.Atan2(plotAt.X + 0.5 - entity.Pos.X, plotAt.Z + 0.5 - entity.Pos.Z);
            }
            workTime += dt * pace;
            if (workTime < workSeconds) return true;
            Doing(step == Step.Patch ? DigPatch(tp, plotAt) : LayPlot(tp, plotAt), false);
            if (npcId != null && Mod is { } done) SoilPlotWork.Release(done, plotAt, npcId);
            tp.SaveCarry();
            return false;
        }

        if (step == Step.FetchEarth)
        {
            if (!Arrived(2.5)) return true;
            var material = Membership()?.town is { } t && Mod?.Roads is { } roads ? roads.Material(t) : RoadWork.IsEarth;
            int have = tp.Carry.Where(s => material(s.Itemstack)).Sum(s => s.StackSize);
            int got = TownStorage.Take(world, target, tp.Carry, s => material(s), Math.Max(0, (material == (System.Func<ItemStack?, bool>)PitFence.IsDoor ? 1 : EarthCarried) - have));
            tp.SaveCarry();
            if (got == 0) retryAfterMs = entity.World.ElapsedMilliseconds + 10_000;
            Doing($"took {got} paving from storage", false);
            return false;
        }

        if (step == Step.Pave && paveCell != null)
        {
            if (!working)
            {
                if (npcId != null) Mod?.Roads?.Hold(paveCell, npcId);
                if (!Beside(paveCell)) return true;
                pathTraverser.Stop();
                if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
                workAnims = AnimationUtil.Start(entity, workAnimation);
                working = true;
            }
            workTime += dt * pace;
            if (workTime < workSeconds * 0.6f) return true;
            var paving = Membership()?.town is { } of && Mod?.Roads is { } r ? r.Material(of) : RoadWork.IsEarth;
            var earthSlots = tp.Carry.Where(s => paving(s.Itemstack)).ToList();
            var dug = new List<ItemStack>();
            // Done by someone else meanwhile, or wanting more than is carried: neither is a fault in the cell (decision 650)
            if (Membership()?.town is { } still && Mod?.Roads is { } roads
                && (!roads.StillWanted(still, paveCell) ? "that road was laid already; moving on"
                    : earthSlots.Sum(s => s.StackSize) < roads.NeedOf(paveCell) ? "that road cell takes more than they carry; moving on" : null) is { } skip)
            {
                if (npcId != null) roads.Release(paveCell, npcId);
                Doing(skip, false);
                return false;
            }
            bool laid = Membership()?.town is { } own && Mod?.Roads?.Pave(own, paveCell, earthSlots, dug, Mod.Digging!.DropsOf) == true;
            foreach (var d in dug) TownStorage.GiveOrDrop(world, tp.Carry, d, entity.Pos.XYZ);
            if (npcId != null) Mod?.Roads?.Release(paveCell, npcId);
            if (!laid)
            {
                Mod?.Roads?.SetAside(paveCell);
                var over = string.Join(", ", Enumerable.Range(0, 4).Select(i => world.BlockAccessor.GetBlock(paveCell.UpCopy(i)).Code?.Path ?? "air"));
                entity.Api.Logger.Notification("[VintageTowns] Could not lay at {0}, {1}, {2} (up to {3}, carrying {4}); from the ground up: {5}", paveCell.X, paveCell.Y, paveCell.Z, Mod?.Roads?.TargetOf(paveCell), earthSlots.Sum(s => s.StackSize), over);
            }
            tp.SaveCarry();
            Doing(laid ? $"laid road at {new BlockCoord(paveCell.X, paveCell.Y, paveCell.Z)}" : "could not lay road there; moving on", false);
            return false;
        }

        if (step == Step.Deliver)
        {
            if (!Arrived(2.5)) return true;
            int moved = Membership()?.town is { } own
                ? TownStorage.DepositWhereItBelongs(world, own, target, Deliverable(tp, Mod?.Roads?.HasWork(own) == true, Mod?.Roads?.Lidding(own) == true).ToList(), entity.Pos.XYZ)
                : TownStorage.Deposit(world, target, tp.Carry);
            tp.SaveCarry();
            if (moved == 0)
            {
                retryAfterMs = entity.World.ElapsedMilliseconds + 30_000;   // never straight back to a store that took nothing (decision 465)
                world.Logger.Notification("[VintageTowns] {0} could put nothing away at {1}, carrying {2}", entity.GetName(), target,
                    string.Join(", ", Deliverable(tp).Select(s => s.Itemstack!.Collectible.Code.ToString())));
            }
            Doing($"delivered {moved} item(s) to storage at {target}", false);
            return false;
        }

        if (step == Step.FetchLadders)
        {
            if (!Arrived(2.5)) return true;
            int have = tp.Carry.Where(s => DigFinder.IsLadder(s.Itemstack)).Sum(s => s.StackSize);
            int got = TownStorage.Take(world, target, tp.Carry, DigFinder.IsLadder, Math.Max(0, LaddersCarried - have));
            tp.SaveCarry();
            Doing($"took {got} ladder(s) from storage", false);
            return false;
        }

        if (step == Step.FetchShovel)
        {
            if (!Arrived(2.5)) return true;
            var inv = TownStorage.Inventory(world, target);
            var slot = inv?.FirstOrDefault(s => IsShovel(s.Itemstack));
            var hand = tp.RightHandItemSlot;
            if (slot == null || hand == null) { Doing("the shovel was gone from storage", false); return false; }
            if (!hand.Empty) TownStorage.GiveOrDrop(world, tp.Carry, hand.TakeOutWhole(), entity.Pos.XYZ);
            hand.Itemstack = slot.TakeOutWhole();
            slot.MarkDirty();
            hand.MarkDirty();
            tp.SaveCarry();
            Doing("took a shovel from storage", false);
            return false;
        }

        if (spot == null) return false;
        if (!working)
        {
            if (!Arrived(2.4)) return true;
            pathTraverser.Stop();
            if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
            workAnims = AnimationUtil.Start(entity, workAnimation);
            working = true;
            double dx = spot.X + 0.5 - entity.Pos.X, dz = spot.Z + 0.5 - entity.Pos.Z;
            entity.Pos.Yaw = (float)Math.Atan2(dx, dz);
        }

        workTime += dt * pace;
        if (workTime < workSeconds) return true;

        Doing(Dig(tp, spot), false);
        if (npcId != null) Mod?.Digging?.Release(spot, npcId);
        tp.SaveCarry();
        return false;
    }

    private string DigClay(EntityTownsperson tp, BlockPos pos)
    {
        var ba = world.BlockAccessor;
        if (Mod?.Digging is not { } digging || !ClayDig.StillGood(ba, pos)) return "that clay could not be dug any more; moving on";
        var drops = digging.DropsOf(pos);
        if (Membership()?.town is { } town) ClayDig.Share(world, town, pos, drops);
        ba.SetBlock(0, pos);
        ba.TriggerNeighbourBlockUpdate(pos);
        var hand = Hand;
        hand.Itemstack?.Collectible.DamageItem(world, entity, hand, 1, true);
        hand.MarkDirty();
        int count = 0;
        foreach (var drop in drops)
        {
            count += drop.StackSize;
            TownStorage.GiveOrDrop(world, tp.Carry!, drop, entity.Pos.XYZ);
        }
        return $"dug {count} clay at {new BlockCoord(pos.X, pos.Y, pos.Z)}";
    }

    private string Dig(EntityTownsperson tp, BlockPos pos)
    {
        var mod = Mod!;
        var ba = world.BlockAccessor;
        if (!mod.Digging!.CanDig(pos)) return "that spot could not be dug any more; moving on";
        // Never dig out the ground under someone's feet
        if (Math.Abs(pos.X + 0.5 - entity.Pos.X) < 0.6 && Math.Abs(pos.Z + 0.5 - entity.Pos.Z) < 0.6 && entity.Pos.Y >= pos.Y) return "was standing on it; moving on";

        ItemSlot? ladderSlot = null;
        if (spotLadder)
        {
            ladderSlot = tp.Carry!.FirstOrDefault(s => DigFinder.IsLadder(s.Itemstack));
            if (ladderSlot == null) return "had no ladder for the ladder spot; moving on";
            if (!mod.Digging.WallHolds(pos, spotWall)) return "nothing to hang a ladder on there; moving on";
        }

        var drops = mod.Digging.DropsOf(pos);
        ba.SetBlock(0, pos);
        if (Membership()?.town is { } home)   // counted, so that a pit hardly dug is not taken for a hollow (decision 647)
            foreach (var area in WorkAreas.Pair(home.Markers, WorkAreas.Digging).areas)
            {
                string key = PitPlan.Key(area.MinX, area.MinZ);
                if (area.Contains(pos.X, pos.Z) && home.PitDigs.TryGetValue(key, out int had)) home.PitDigs[key] = had + 1;
            }
        string laddered = "";
        if (ladderSlot != null)
        {
            if (mod.Digging.PlaceLadder(pos, spotWall, ladderSlot.Itemstack!)) { ladderSlot.TakeOut(1); ladderSlot.MarkDirty(); laddered = ", ladder hung"; }
            else entity.Api.Logger.Warning("[VintageTowns] {0} could not hang a ladder at {1} (wall side {2})", entity.GetName(), new BlockCoord(pos.X, pos.Y, pos.Z), spotWall);
        }
        ba.TriggerNeighbourBlockUpdate(pos);
        var hand = Hand;
        hand.Itemstack?.Collectible.DamageItem(world, entity, hand, 1, true);
        hand.MarkDirty();
        int count = 0;
        foreach (var drop in drops)
        {
            count += drop.StackSize;
            TownStorage.GiveOrDrop(world, tp.Carry!, drop, entity.Pos.XYZ);
        }
        // Flint turns up in the digging, so tools can always be replaced (decision 527)
        if (world.Rand.NextDouble() < Bootstrap.FlintChance && Membership()?.town is { } miner && HunterWork.Stored(world, miner, s => s?.Collectible?.Code?.Path == "flint") < Bootstrap.FlintWanted
            && world.GetItem(new AssetLocation("game:flint")) is { } flint)
            TownStorage.GiveOrDrop(world, tp.Carry!, new ItemStack(flint), entity.Pos.XYZ);
        return $"dug {count} soil at {new BlockCoord(pos.X, pos.Y, pos.Z)}{laddered}";
    }
}
