using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// Looking after the bees (decision 613): take an empty skep to a wild hive and bring it home with a colony, set skeps out in the
/// apiary, plant flowers by it, and harvest a full skep whenever another is left to fill its place.
/// </summary>
public class AiTaskTownBeekeeper : AiTaskTownBase
{
    public const string Code = "vintagetowns-beekeeper";

    private enum Step { Deliver, FetchSkep, Walk, TakeColony, SetColony, SetEmpty, PickFlower, PlantFlower, Harvest, Fetch, Make }

    private Recipe? making;
    private System.Func<ItemStack, bool> wanted = _ => false;
    private int wantedCount;

    private const float WorkSeconds = 4f;
    private const double Stride = 30;

    private Step step;
    private BlockCoord target;
    private float workTime;
    private TownFind? hive;
    private readonly List<int> armful = new();   // the block ids of flowers dug up and on their way to the apiary
    private int misses;
    private long flowersLookedMs;
    private List<BlockCoord> wild = new();   // wild flowers found and not yet dug
    private BlockCoord? source;
    private double stayHomeUntilDay;

    public AiTaskTownBeekeeper(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig) { }

    private EntityTownsperson? Person => entity as EntityTownsperson;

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

    private static BlockCoord Of(BlockPos p) => new(p.X, p.Y, p.Z);
    private static bool IsHoney(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } code && code.Path == "honeycomb";

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (town.Apiary is not { } apiary) return Why("the town keeps no bees");
        if (BeeWork.Keeper(town)?.Id != npc.Id) return Why("not the beekeeper");
        if (TakingDayOff(town, npc)) return Why("taking the day off");
        if (Person is not { Carry: { } bag }) return Why("not ready");
        pace = PaceOf(npc);
        hurry = 1f;
        double hour = world.Calendar.HourOfDay;
        if (hour < 6 || hour > 18) return Why("not the time of day for bees");
        var ba = world.BlockAccessor;
        if (BeeWork.Look(ba, apiary) is not { } places) return Why("the apiary is not in sight");
        var from = entity.Pos.XYZ;

        // What was harvested goes to storage
        if (bag.FirstOrDefault(s => IsHoney(s.Itemstack)) is { } comb && TownStorage.FindNearestWithRoomFor(world, town, from, comb) is { } shelf)
            return Go(Step.Deliver, shelf, $"bringing honeycomb to storage at {shelf}");

        // A skep left unharvested while there is no room for more honeycomb
        int ripe = !Discards.StorehouseRoom(world, town) && Stockpile.Full(Discards.Held(world, town), "honeycomb") ? 0 : places.ripe.Count;
        var tp = Person!;
        var skep = bag.FirstOrDefault(s => BeeWork.IsEmptySkep(s.Itemstack));
        var stored = skep == null ? TownStorage.FindNearest(world, town, from, BeeWork.IsEmptySkep) : null;
        // With none stored the keeper weaves one, when there is reed and clay for it
        var weave = skep == null && stored == null ? Weaving(town, tp) : null;
        bool winter = world.Calendar.GetSeason(entity.Pos.AsBlockPos) == EnumSeason.Winter;
        // The long walk is only set out on in the morning, so there is daylight to come home by
        hive = !winter && hour < 13 && world.Calendar.TotalDays >= stayHomeUntilDay ? BeeWork.WildHive(town) : null;
        int flowers = BeeWork.Flowers(ba, apiary);

        var task = Bees.Next(places.full.Count, ripe, places.empty.Count, places.bare.Count, town.Colony != null,
            skep != null || stored != null || weave != null, hive != null, flowers, armful.Count > 0 || wild.Count > 0 || world.ElapsedMilliseconds >= flowersLookedMs);
        // Met on the way out, a danger is marked and the walk left a while, not gone back to as soon as it is out of sight
        if (task is Bees.Task.GoToWildHive or Bees.Task.PlantFlower && Danger(town)) return Why("a danger about: not going out");
        switch (task)
        {
            case Bees.Task.Harvest:
                return Go(Step.Harvest, Of(places.ripe[0]), $"going to take honey at {Of(places.ripe[0])}");
            case Bees.Task.SetColony:
            {
                var at = Of(places.empty.Count > 0 ? places.empty[0] : places.bare[0]);
                return Far(town, at) ?? Go(Step.SetColony, at, $"bringing bees to the apiary at {at}");
            }
            case Bees.Task.GoToWildHive:
            {
                if (skep == null) return Skep(town, tp, bag, stored?.storage, weave);
                return Far(town, hive!.Pos) ?? (Ground(hive.Pos.X, hive.Pos.Z) is { } under
                    ? Go(Step.TakeColony, under, $"going to the wild bees at {hive.Pos}")
                    : Lost(town, "nobody can stand under the wild hive"));
            }
            case Bees.Task.SetEmpty:
                if (skep == null) return Skep(town, tp, bag, stored?.storage, weave);
                return Go(Step.SetEmpty, Of(places.bare[0]), $"setting out a skep at {Of(places.bare[0])}");
            case Bees.Task.PlantFlower:
            {
                // An armful is dug before any are planted, while more grow close by
                var more = armful.Count < Bees.FlowersWanted - flowers ? FlowerToDig(town, apiary) : null;
                if (armful.Count > 0 && (more is not { } next || next.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) > 24 * 24) && PlantingSpot(apiary) is { } soil)
                    return Far(town, soil) ?? Go(Step.PlantFlower, soil, "planting flowers for the bees");
                if (more is { } dig) return Far(town, dig) ?? Go(Step.PickFlower, dig, $"going to dig up flowers at {dig}");
                break;
            }
        }
        // Nothing to do here is not what they are about today: the line they show is left to their own work
        return Why(places.full.Count == 0 && town.Colony == null ? "waiting for a skep or wild bees" : "the bees are seen to");
    }

    private Recipe? Weaving(TownData town, EntityTownsperson tp) => new[] { "skep", "skep-papyrus" }
        .Select(id => Recipes.Find(id) is { } r ? TownCrafting.Doable(world, town, tp, r) : null).FirstOrDefault(r => r != null);

    /// <summary>The next step to an empty skep in the bag: from storage, or woven from what is fetched for it.</summary>
    private bool Skep(TownData town, EntityTownsperson tp, IInventory bag, BlockCoord? stored, Recipe? weave)
    {
        if (stored is { } shelf) return Go(Step.FetchSkep, shelf, "fetching an empty skep");
        if (weave == null) return Why("no skep and nothing to weave one from");
        var here = Of(entity.Pos.AsBlockPos);
        if (TownCrafting.Ready(tp, weave)) { making = weave; return Go(Step.Make, here, "weaving a skep"); }
        if (!bag.Any(s => s.Empty) || TownCrafting.NextFetch(world, town, tp, weave) is not { } part
            || Recipes.Missing(weave, TownCrafting.InBag(tp)) is not { Count: > 0 } need) return Why("nothing to fetch for a skep");
        wanted = s => need[0].need.Matches(TownCrafting.CodeOf(s));
        wantedCount = need[0].missing;
        return Go(Step.Fetch, part, "fetching what a skep is made of");
    }

    /// <summary>A stretch of the way somewhere far off; null when it is near enough to go straight to.</summary>
    private bool? Far(TownData town, BlockCoord far)
    {
        double dx = far.X - entity.Pos.X, dz = far.Z - entity.Pos.Z, length = Math.Sqrt(dx * dx + dz * dz);
        if (length <= Stride) return null;
        if (Membership()?.npc is { } npc) Mod?.Gathering?.Bound(town, npc.Id, new BlockPos(far.X, town.Center.Y, far.Z));
        double stride = Math.Min(1, Exploration.LegLength / length);
        return Ground((int)(entity.Pos.X + dx * stride), (int)(entity.Pos.Z + dz * stride)) is { } leg
            ? Go(Step.Walk, leg, $"walking to {far} for the bees")
            : Why("waiting to see the way");
    }

    private bool Danger(TownData town)
    {
        var met = world.GetNearestEntity(entity.Pos.XYZ, Threats.Sight, 8, e => e.Alive && e.Code?.Path is { } p && Threats.NameOf(p) != null);
        if (met?.Code?.Path is not { } path || Threats.NameOf(path) is not { } name) return false;
        var at = met.Pos.AsBlockPos;
        Threats.Mark(town.Threats, new TownFind { Kind = name, Pos = Of(at), Count = 1, Day = world.Calendar.TotalDays }, world.Calendar.TotalDays);
        Log("met a {0} at {1}: not going out for a while", name, Of(at));
        stayHomeUntilDay = world.Calendar.TotalDays + 1.0 / 12;   // a couple of hours
        return true;
    }

    private bool Lost(TownData town, string why)
    {
        if (hive != null) town.PickedOver.Add(hive.Pos);
        return Why(why);
    }

    private BlockCoord? FlowerToDig(TownData town, BlockCoord apiary)
    {
        var ba = world.BlockAccessor;
        wild.RemoveAll(f => !BeeWork.IsBeeFlower(ba.GetBlock(new BlockPos(f.X, f.Y, f.Z))));
        if (wild.Count > 0) return NearestWild();
        if (world.ElapsedMilliseconds < flowersLookedMs) return null;
        flowersLookedMs = world.ElapsedMilliseconds + 60_000;
        // Wild ones about the town, clear of the apiary and of anything built
        var found = new List<BlockCoord>();
        void Search(int cx, int cz, int radius)
        {
            ba.WalkBlocks(new BlockPos(cx - radius, Math.Max(1, town.Center.Y - 8), cz - radius), new BlockPos(cx + radius, town.Center.Y + 12, cz + radius), (block, x, y, z) =>
            {
                if (BeeWork.IsBeeFlower(block) && (Math.Abs(x - apiary.X) > 8 || Math.Abs(z - apiary.Z) > 9)
                    && !town.Standing().Any(b => x >= b.Area.X && x < b.Area.X + b.Area.Width && z >= b.Area.Z && z < b.Area.Z + b.Area.Depth))
                    found.Add(new BlockCoord(x, y, z));
            });
        }
        Search(apiary.X, apiary.Z, 48);
        // None near: the nearest place a scout saw some
        if (found.Count == 0 && town.Finds.Where(f => f.Kind == Exploration.Flowers && !town.PickedOver.Contains(f.Pos)
                && f.Pos.DistanceSq(apiary.X, f.Pos.Y, apiary.Z) <= Bees.Furthest * Bees.Furthest)
            .OrderBy(f => f.Pos.DistanceSq(apiary.X, f.Pos.Y, apiary.Z)).FirstOrDefault() is { } patch)
        {
            if (ba.GetChunkAtBlockPos(new BlockPos(patch.Pos.X, patch.Pos.Y, patch.Pos.Z)) == null) { flowersLookedMs = 0; return patch.Pos; }
            Search(patch.Pos.X, patch.Pos.Z, 16);
            if (found.Count == 0) town.PickedOver.Add(patch.Pos);
        }
        if (found.Count == 0) { flowersLookedMs = world.ElapsedMilliseconds + 10 * 60_000; return null; }
        wild = found;
        flowersLookedMs = 0;
        return NearestWild();
    }

    private BlockCoord NearestWild()
    {
        var nearest = wild.OrderBy(f => f.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z)).First();
        source = nearest;
        return nearest;
    }

    private BlockCoord? PlantingSpot(BlockCoord apiary)
    {
        var ba = world.BlockAccessor;
        var p = new BlockPos(0, 0, 0);
        // Both sides of the row of skeps, a step back from it
        foreach (int dz in new[] { 2, -2, 3, -3, 4, -4 })
            foreach (int dx in new[] { 0, 1, -1, 2, -2, 3, -3, 4, -4 })
                for (int dy = 0; dy >= -1; dy--)
                {
                    p.Set(apiary.X + dx, apiary.Y + dy, apiary.Z + dz);
                    var here = ba.GetBlock(p);
                    if ((here.Id == 0 || here.Replaceable >= 6000 && !here.IsLiquid() && !BeeWork.IsBeeFlower(here))
                        && ba.GetBlock(p.DownCopy()).Code?.Path.StartsWith("soil-") == true)
                        return Of(p);
                }
        return null;
    }

    public override void StartExecute()
    {
        base.StartExecute();
        workTime = 0;
        WalkTo(target, 1.6f);
    }

    private bool Arrived(double within) => reached || target.DistanceSq(entity.Pos.X - 0.5, entity.Pos.Y, entity.Pos.Z - 0.5) <= within * within;

    public override bool ContinueExecute(float dt)
    {
        var tp = Person;
        var town = Membership()?.town;
        if (tp?.Carry is not { } bag || town?.Apiary is not { } apiary) return false;
        if (failed)
        {
            // A wild hive or a flower nobody can get to is left after a few tries
            if (++misses >= 3)
            {
                misses = 0;
                if (step == Step.TakeColony && hive != null) town.PickedOver.Add(hive.Pos);
                if (step == Step.PickFlower && source is { } unreachable) wild.Remove(unreachable);
                flowersLookedMs = world.ElapsedMilliseconds + 10 * 60_000;
            }
            retryAfterMs = world.ElapsedMilliseconds + 20_000;
            return false;
        }
        if (!Arrived(2.6)) return true;
        if (step is not (Step.Deliver or Step.FetchSkep or Step.Fetch or Step.Walk) && (workTime += dt) < WorkSeconds) return true;
        misses = 0;
        var ba = world.BlockAccessor;
        var at = new BlockPos(target.X, target.Y, target.Z);
        switch (step)
        {
            case Step.Deliver:
            {
                var load = bag.Where(s => !s.Empty && (IsHoney(s.Itemstack) || s.Itemstack.Collectible.Code.Path is "cattailtops" or "papyrustops")).ToList();
                int moved = TownStorage.DepositWhereItBelongs(world, town, target, load, entity.Pos.XYZ);
                if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                tp.SaveCarry();
                break;
            }
            case Step.FetchSkep:
                if (TownStorage.Take(world, target, bag, BeeWork.IsEmptySkep, 1) == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                tp.SaveCarry();
                break;
            case Step.Fetch:
                if (TownStorage.Take(world, target, bag, wanted, wantedCount) == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                tp.SaveCarry();
                break;
            case Step.Make:
                if (making != null) Log("wove a skep: {0}", TownCrafting.Craft(world, tp, making).message);
                break;
            case Step.TakeColony:
            {
                if (hive == null || bag.FirstOrDefault(s => BeeWork.IsEmptySkep(s.Itemstack)) is not { } skep) break;
                bool there = false;
                ba.WalkBlocks(new BlockPos(hive.Pos.X - 6, hive.Pos.Y - 6, hive.Pos.Z - 6), new BlockPos(hive.Pos.X + 6, hive.Pos.Y + 8, hive.Pos.Z + 6),
                    (block, x, y, z) => there |= block is BlockBeehive);
                if (!there) { Lost(town, "found no bees where they were seen"); break; }
                town.Colony = skep.Itemstack!.Collectible.Code.Path.Split('-')[1];
                skep.TakeOut(1);
                skep.MarkDirty();
                tp.SaveCarry();
                Log("took a colony from the wild bees at {0}", hive.Pos);
                break;
            }
            case Step.SetColony:
            {
                if (town.Colony is not { } material || world.GetBlock(new AssetLocation("game", $"skep-{material}-populated-east")) is not { } full) break;
                ba.SetBlock(full.BlockId, at, new ItemStack(full));
                town.Colony = null;
                Log("set a skep of bees down at {0}", target);
                break;
            }
            case Step.SetEmpty:
            {
                if (bag.FirstOrDefault(s => BeeWork.IsEmptySkep(s.Itemstack)) is not { } slot || slot.Itemstack!.Block is not { } empty) break;
                ba.SetBlock(empty.BlockId, at, slot.Itemstack);
                slot.TakeOut(1);
                slot.MarkDirty();
                tp.SaveCarry();
                Log("set out an empty skep at {0}", target);
                break;
            }
            case Step.PickFlower:
            {
                var block = ba.GetBlock(at);
                wild.Remove(target);
                if (!BeeWork.IsBeeFlower(block)) break;
                armful.Add(block.BlockId);
                ba.SetBlock(0, at);
                break;
            }
            case Step.PlantFlower:
                // The whole armful goes in, a flower to each spot
                while (armful.Count > 0 && PlantingSpot(apiary) is { } soil)
                {
                    ba.SetBlock(armful[0], new BlockPos(soil.X, soil.Y, soil.Z));
                    armful.RemoveAt(0);
                }
                Log("planted flowers by the bees: {0} about now", BeeWork.Flowers(ba, apiary));
                break;
            case Step.Harvest:
            {
                var block = ba.GetBlock(at);
                if (block is not BlockSkep || ba.GetBlockEntity(at) is not BlockEntityBeehive { Harvestable: true }) break;
                var got = block.GetDrops(world, at, null) ?? Array.Empty<ItemStack>();
                ba.SetBlock(0, at);
                string took = string.Join(", ", got.Select(s => $"{s.StackSize} {s.Collectible.Code.Path}"));   // handing them over empties the stacks
                Tally.Gained(world, "beekeeper", bag, () =>
                {
                    foreach (var stack in got) TownStorage.GiveOrDrop(world, bag, stack, entity.Pos.XYZ);
                });
                tp.SaveCarry();
                Log("took {1} from the skep at {0}", target, took);
                break;
            }
        }
        return false;
    }

    private void Log(string what, params object[] with) =>
        entity.Api.Logger.Notification("[VintageTowns] " + (Membership()?.npc.Name ?? "the beekeeper") + " " + what, with);
}
