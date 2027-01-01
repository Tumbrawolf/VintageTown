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

/// <summary>
/// The potter's day (decisions 515 and 521): shape jugs and storage vessels at the workshop, fill and light the pit kilns, and take
/// what comes out of them to storage.
/// </summary>
public class AiTaskTownPotter : AiTaskTownBase
{
    public const string Code = "vintagetowns-potter";

    private enum Step { Deliver, Fetch, Make, Load, Light, Empty, Level, Build }

    private readonly double bedtimeHour, wakeHour;
    private Step step;
    private BlockCoord target, kiln;
    private Recipe? making;
    private float workTime, workNeeded;
    private bool working;
    private List<string> workAnims = new();
    private double lightAfterHours;
    private long siteAfterMs;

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

    private static bool Fired(ItemStack? s) => WaterWork.IsJug(s) || KitchenWork.IsPot(s) || ChestMaker.TierOf(s) == StorageTiers.Vessel
        || s != null && Pottery.Wares(0).Any(w => Is(w.Fired, s))
        || SmithWork.Path(s) is var p && (p.StartsWith("toolmold-") && p.Contains("-fired") || p.StartsWith("ingotmold-") && p.EndsWith("-fired"));
    private static bool Is(string pattern, ItemStack? s) => s != null && Ingredient.Of(1, pattern).Matches(s.Collectible.Code.ToString());
    private static bool Cookware(ItemStack? s) => KitchenWork.IsPot(s) || KitchenWork.IsMeal(s);
    private static bool RawJug(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("jug-") && c.Path.EndsWith("-raw");
    private static bool RawVessel(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("storagevessel-") && c.Path.EndsWith("-raw");

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (JobToday(npc) != Jobs.Potter) return Why("not a potter");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        if (entity is not EntityTownsperson { Carry: { } bag } tp || Mod is not { } mod) return Why("not ready");
        if (Needs.IsSleepTime(world.Calendar.HourOfDay, bedtimeHour, wakeHour)) return Why("asleep hours");
        pace = PaceOf(npc);
        var ba = world.BlockAccessor;

        town.Kilns.RemoveAll(k => KilnWork.Of(ba, k) == KilnWork.State.Lost);
        var states = town.Kilns.Select(k => (at: k, state: KilnWork.Of(ba, k))).ToList();

        foreach (var (at, state) in states)
            if (state == KilnWork.State.Done && bag.Any(s => s.Empty)) return GoToKiln(Step.Empty, at, "going to empty a kiln");
        foreach (var (at, state) in states)
            if (state == KilnWork.State.Uneven) return GoToKiln(Step.Level, at, "going to level the ground for a kiln");
        if (bag.Any(s => Fired(s.Itemstack)) && Deliver(town, bag, s => Fired(s.Itemstack)) is { } shelved) return shelved;
        if (world.Calendar.TotalHours >= lightAfterHours)
            foreach (var (at, state) in states)
                if (state == KilnWork.State.Unlit) return GoToKiln(Step.Light, at, "going to light a kiln");

        int jugs = HunterWork.Stored(world, town, WaterWork.IsJug), vessels = HunterWork.Stored(world, town, s => ChestMaker.TierOf(s) == StorageTiers.Vessel);
        int rawJugs = HunterWork.Stored(world, town, RawJug) + bag.Where(s => RawJug(s.Itemstack)).Sum(s => s.StackSize);
        int rawVessels = HunterWork.Stored(world, town, RawVessel) + bag.Where(s => RawVessel(s.Itemstack)).Sum(s => s.StackSize);
        // Pots with a meal in them or over the fire are still the town's pots
        int pots = HunterWork.Stored(world, town, Cookware) + (KitchenWork.Of(world, town.Firepit) is KitchenWork.State.Cooking or KitchenWork.State.Done or KitchenWork.State.Stalled ? 1 : 0);
        int rawPots = HunterWork.Stored(world, town, KitchenWork.IsRawPot) + bag.Where(s => KitchenWork.IsRawPot(s.Itemstack)).Sum(s => s.StackSize);
        bool canShapePot = new[] { "pot-blue", "pot-red", "pot-fire" }.Any(id => TownCrafting.Doable(world, town, tp, Recipes.Find(id)!) != null);
        bool canShapeJug = new[] { "jug-blue", "jug-red", "jug-fire" }.Any(id => TownCrafting.Doable(world, town, tp, Recipes.Find(id)!) != null);
        var wares = Pottery.Wares(town.Npcs.Count, TileWork.Wanted(town), MasonryWork.Wanted(town));
        var fired = wares.ToDictionary(w => w.Id, w => HunterWork.Stored(world, town, s => Is(w.Fired, s)));
        var raw = wares.ToDictionary(w => w.Id, w => HunterWork.Stored(world, town, s => Is(w.Raw, s)) + bag.Where(s => Is(w.Raw, s.Itemstack)).Sum(s => s.StackSize));
        var firing = wares.ToDictionary(w => w.Id, _ => 0);
        // What is in the kilns counts towards the stock, or it would be made twice
        foreach (var (at, state) in states)
            if (state is KilnWork.State.Unlit or KilnWork.State.Burning or KilnWork.State.Done
                && ba.GetBlockEntity(new Vintagestory.API.MathTools.BlockPos(at.X, at.Y, at.Z)) is Vintagestory.GameContent.BlockEntityContainer held)
                for (int i = 0; i < 4 && i < held.Inventory.Count; i++)
                {
                    var s = held.Inventory[i].Itemstack;
                    if (wares.FirstOrDefault(w => Is(w.Raw, s) || Is(w.Fired, s)) is { } ware) { firing[ware.Id] += s!.StackSize; continue; }
                    if (KitchenWork.IsRawPot(s) || KitchenWork.IsPot(s)) pots += s!.StackSize;
                    else if (RawJug(s) || WaterWork.IsJug(s)) jugs += s!.StackSize;
                    else if (RawVessel(s) || Fired(s)) vessels += s!.StackSize;
                }

        // The oven comes before more pots, once there is a quern to grind for it (decision 558)
        if (town.Quern != null && town.Oven == null && pots >= 1)
        {
            var clay = new Recipe("oven", "clay oven", "item:game:firewood", 1, new[] { Ingredient.Of(Cooking.OvenClay, "game:clay-*") });
            if (TownCrafting.Ready(tp, clay))
            {
                // Where it cannot be got at, the potting goes on without it
                if (ChestMaker.Spot(world, town) is { } spot && Beside(spot, 0) != null) return GoToKiln(Step.Build, spot, "going to build an oven");
            }
            else if (Recipes.Missing(clay, TownCrafting.Held(world, town, tp)).Count == 0 && bag.Any(s => s.Empty)
                && TownCrafting.NextFetch(world, town, tp, clay) is { } more) return Fetch(clay, more, "fetching clay for an oven");
        }

        string waiting = "no clay to shape";
        // A crucible or mould the smith waits on is fired before any more pots (decision 578)
        var smithware = town.Npcs.Any(n => n.Job == Jobs.Smith) ? RawSmithware(town, bag) : null;
        bool CanShape(string id) => new[] { "blue", "red", "fire" }.Any(c => TownCrafting.Doable(world, town, tp, Recipes.Find(id + "-" + c)!) != null);
        var next = smithware != null ? Pottery.SmithLoad(smithware) : Pottery.NextLoad(jugs, rawJugs, vessels, rawVessels, canShapeJug, pots, rawPots, canShapePot);
        // A household ware goes in when the kiln would be full of it, or no more of it can be shaped
        if (next == null && wares.FirstOrDefault(w => fired[w.Id] + firing[w.Id] < w.Keep && raw[w.Id] > 0 && (raw[w.Id] >= w.PerKiln || !CanShape(w.Id))) is { } due)
            next = Pottery.WareLoad(due, System.Math.Min(raw[due.Id], due.PerKiln));
        if (next is { } load)
        {
            var free = states.Where(s => s.state == KilnWork.State.Ready).Select(s => (BlockCoord?)s.at).FirstOrDefault();
            // Looking for a spot reads a lot of ground: not again for a while when there was none
            if (free == null && town.Kilns.Count < Pottery.Kilns && world.ElapsedMilliseconds >= siteAfterMs)
            {
                if (KilnWork.Site(world, town) is { } fresh)
                {
                    town.Kilns.Add(fresh);
                    if (KilnWork.Of(ba, fresh) == KilnWork.State.Uneven) return GoToKiln(Step.Level, fresh, "going to level the ground for a kiln");
                    free = fresh;
                }
                else
                {
                    waiting = "nowhere in the kiln yard will do for a pit kiln";
                    siteAfterMs = world.ElapsedMilliseconds + 5 * 60_000;
                }
            }
            bool room = free != null;
            if (room && TownCrafting.Ready(tp, load))
            {
                making = load;
                return GoToKiln(Step.Load, free!.Value, "going to fill a kiln");
            }
            else if (room && Recipes.Missing(load, TownCrafting.Held(world, town, tp)).Count == 0)
            {
                if (TownCrafting.NextFetch(world, town, tp, load) is { } fetch) return Fetch(load, fetch, "fetching pots and fuel for the kiln");
            }
            else if (room)
            {
                waiting = "waiting for dry grass, sticks or firewood for the kiln";
                if (Recipes.Missing(load, TownCrafting.Held(world, town, tp)).Any(x => x.need.Matches("game:firewood"))
                    && Recipes.Find("firewood") is { } split && Craft(town, tp, bag, split) is { } splitting) return splitting;
            }
        }

        var household = wares.Where(w => fired[w.Id] + firing[w.Id] + raw[w.Id] < w.Keep)
            .SelectMany(w => new[] { "blue", "red", "fire" }.Select(c => w.Id + "-" + c));
        foreach (var id in SmithWork.PotterWants(world, town).Concat(Pottery.Wanted(jugs + rawJugs, vessels + rawVessels, pots + rawPots)).Concat(household))
            if (Recipes.Find(id) is { } shape && Craft(town, tp, bag, shape) is { } shaping) return shaping;

        if (Deliver(town, bag, s => !s.Empty) is { } put) return put;
        bool stocked = jugs >= Pottery.Jugs && vessels >= Pottery.Vessels && pots >= Cooking.PotsWanted;
        return Doing(NoWork(stocked ? "the town has the pots it needs" : states.Any(s => s.state == KilnWork.State.Burning) ? "waiting on the kiln" : waiting, Jobs.Potter), false);
    }

    /// <summary>The code of a raw crucible or mould waiting to be fired, in the bag or in storage; null when there is none.</summary>
    private string? RawSmithware(TownData town, IInventory bag)
    {
        static bool Raw(string p) => (p.StartsWith("crucible-") || p.StartsWith("toolmold-") || p.StartsWith("ingotmold-")) && p.Contains("-raw");
        var found = bag.Select(s => s.Itemstack).FirstOrDefault(s => Raw(SmithWork.Path(s)))
            ?? town.Holdings.Select(at => TownStorage.Inventory(world, at)?.FirstOrDefault(s => Raw(SmithWork.Path(s.Itemstack)))?.Itemstack).FirstOrDefault(s => s != null);
        return found == null ? null : SmithWork.Path(found);
    }

    private bool Fetch(Recipe recipe, BlockCoord from, string what)
    {
        making = recipe;
        step = Step.Fetch;
        target = from;
        return Doing($"{what} from storage at {target}", true);
    }

    /// <summary>Makes something if the town has what it takes: fetched first, then worked at the bench. Null when it cannot.</summary>
    private bool? Craft(TownData town, EntityTownsperson tp, IInventory bag, Recipe recipe)
    {
        if (TownCrafting.Doable(world, town, tp, recipe) is not { } doable || doable.Id != recipe.Id) return null;
        if (TownCrafting.Ready(tp, doable))
        {
            making = doable;
            step = Step.Make;
            target = KilnWork.Bench(Mod!, town) ?? new BlockCoord((int)entity.Pos.X, (int)entity.Pos.Y, (int)entity.Pos.Z);
            return Doing($"making a {doable.Name}", true);
        }
        if (!bag.Any(s => s.Empty) || TownCrafting.NextFetch(world, town, tp, doable) is not { } fetch) return null;
        return Fetch(doable, fetch, $"fetching what a {doable.Name} takes");
    }

    private bool? Deliver(TownData town, IInventory bag, System.Func<ItemSlot, bool> which)
    {
        if (bag.FirstOrDefault(s => !s.Empty && which(s)) is not { } load || TownStorage.FindNearestWithRoomFor(world, town, entity.Pos.XYZ, load) is not { } shelf) return null;
        step = Step.Deliver;
        target = shelf;
        return Doing($"taking goods to storage at {target}", true);
    }

    /// <summary>
    /// Somewhere to stand by this block. A kiln is sunk in the ground, so beside it is a step up from <paramref name="at"/>; the oven
    /// stands on the floor, so beside that is level with it.
    /// </summary>
    private BlockCoord? Beside(BlockCoord at, int lowest)
    {
        // Ground still to be cut may stand higher than the kiln's rim
        for (int up = lowest; up <= 4; up++)
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1), (2, 0), (-2, 0), (0, 2), (0, -2) })
                if (Mod?.Walkers?.Standable(at.X + dx, at.Y + up, at.Z + dz) == true) return new BlockCoord(at.X + dx, at.Y + up, at.Z + dz);
        return null;
    }

    /// <summary>A kiln is worked from beside it, never from on it.</summary>
    private bool GoToKiln(Step what, BlockCoord at, string doing)
    {
        kiln = at;
        step = what;
        if (Beside(at, what == Step.Build ? 0 : 1) is { } stand)
        {
            target = stand;
            return Doing($"{doing} at {at}", true);
        }
        retryAfterMs = world.ElapsedMilliseconds + 60_000;
        return Doing($"cannot get beside the kiln at {at}", false);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        workNeeded = step is Step.Build ? 30 : step is Step.Make ? 10 : step is Step.Load ? 8 : 3;
        WalkTo(target, 1.6f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (failed || entity is not EntityTownsperson { Carry: { } bag } tp || Membership()?.town is not { } town) return false;
        if (!reached && target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) > 6.25) return true;
        if (step is Step.Make or Step.Load or Step.Light or Step.Empty or Step.Level or Step.Build)
        {
            if (!working)
            {
                pathTraverser.Stop();
                if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
                workAnims = AnimationUtil.Start(entity, "hit");
                working = true;
            }
            workTime += dt * pace;
            if (workTime < workNeeded) return true;
        }

        switch (step)
        {
            case Step.Make when making != null:
                var (ok, message) = TownCrafting.Craft(world, tp, making);
                if (!ok) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                else entity.Api.Logger.Notification("[VintageTowns] {0} made a {1}", entity.GetName(), making.Name);
                Doing(message, false);
                break;
            case Step.Load when making != null:
                if (!KilnWork.Load(world, kiln, bag, making)) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                else entity.Api.Logger.Notification("[VintageTowns] {0} filled a {1} at {2}", entity.GetName(), making.Name, kiln);
                break;
            case Step.Light:
                // Not again at once: rain can put it out
                lightAfterHours = world.Calendar.TotalHours + 2;
                if (KilnWork.Light(world, kiln)) entity.Api.Logger.Notification("[VintageTowns] {0} lit the kiln at {1}", entity.GetName(), kiln);
                else if (bag.Any(s => s.Empty))
                {
                    // The spot is no good any more: the load comes out and another place is found
                    KilnWork.Empty(world, kiln, bag);
                    town.Kilns.Remove(kiln);
                }
                break;
            case Step.Empty:
                int out_ = KilnWork.Empty(world, kiln, bag);
                if (out_ == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                Doing($"took {out_} thing(s) from the kiln", false);
                break;
            case Step.Build:
                int left = Cooking.OvenClay;
                if (bag.Where(s => s.Itemstack?.Collectible.Code.Path.StartsWith("clay-") == true).Sum(s => s.StackSize) < left
                    || !BakeWork.Place(world, town, kiln)) { retryAfterMs = world.ElapsedMilliseconds + 60_000; break; }
                foreach (var slot in bag)
                    if (left > 0 && slot.Itemstack?.Collectible.Code.Path.StartsWith("clay-") == true) { left -= slot.TakeOut(System.Math.Min(left, slot.StackSize)).StackSize; slot.MarkDirty(); }
                entity.Api.Logger.Notification("[VintageTowns] {0} built a clay oven at {1}", entity.GetName(), kiln);
                break;
            case Step.Level:
                if (!KilnWork.Level(world, kiln, bag, entity.Pos.XYZ)) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                break;
            case Step.Fetch:
                if (making == null || TownCrafting.FetchInto(world, target, tp, making) == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                break;
            default:
                int moved = TownStorage.DepositWhereItBelongs(world, town, target, bag, entity.Pos.XYZ);
                if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                Doing($"delivered {moved} item(s) to storage at {target}", false);
                break;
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
