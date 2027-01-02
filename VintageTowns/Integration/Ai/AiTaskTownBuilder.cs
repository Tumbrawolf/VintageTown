using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// The builder's day (decisions 409 and 410): level the staked site and lay its floor, then put up the walls a layer at a time and hang
/// the doors. Goods come from the pile or the chests; what is missing is made on the spot from what there is (decision 403).
/// </summary>
public class AiTaskTownBuilder : AiTaskTownBase
{
    public const string Code = "vintagetowns-builder";
    private const int EarthCarried = 48;

    private enum Step { Deliver, FetchEarth, FetchSoil, Pack, Lay, Fetch, Make, Wall, Door, Roof, Bed, Scaffold, Unscaffold }

    // Roof spots the walkway could not be reached for: laid from the ground instead
    private readonly HashSet<BlockPos> fromGround = new();

    private readonly double bedtimeHour, wakeHour;
    private bool WindingDown => !KeepsOvernight && Needs.IsSleepTime((world.Calendar.HourOfDay + 0.5) % 24.0, bedtimeHour, wakeHour);
    private readonly float workSeconds;
    private readonly string workAnimation;

    private Step step;
    private BlockCoord target;
    private FloorCell? cell;
    private BlockPos? wall;                    // the wall block or door being put up
    private Facing doorFaces;
    private RoofCell? roofCell;
    private BedSpot? bedSpot;
    private System.Func<ItemStack, bool> wanted = _ => false;   // what a fetch is after
    private int wantedCount;
    private Recipe? making;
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

    /// <summary>Who is carrying what the building lacks, by where they stood when it was planned (decision 605).</summary>
    private readonly Dictionary<BlockCoord, EntityTownsperson> lenders = new();

    /// <summary>So few are not worth asking someone for. Only someone close by and near home is walked to: the rest hand it over from where they are.</summary>
    private const int WorthFetching = 4, LenderReach = 32, LenderFromHome = 64;

    /// <summary>The pile chest first, then the nearest town chest, holding something that matches; with none, whoever carries it.</summary>
    private BlockCoord? Source(TownData town, Vec3d from, System.Func<ItemStack, bool> match)
    {
        if (town.Pile is { } pile && TownStorage.Inventory(world, pile.Chest) is { } inv && inv.Any(s => s.Itemstack != null && match(s.Itemstack)))
            return pile.Chest;
        return TownStorage.FindNearest(world, town, from, match)?.storage ?? Carrier(town, from, match);
    }

    /// <summary>
    /// A townsperson with this in their bag: goods that could not be stored, or were never taken back, would otherwise hold up
    /// the building for days. Tools stay with their owners. Someone too far off, or who walks off, is not followed: the goods
    /// pass across from wherever they are.
    /// </summary>
    private BlockCoord? Carrier(TownData town, Vec3d from, System.Func<ItemStack, bool> match)
    {
        System.Func<ItemStack, bool> spare = s => s.Collectible.Tool == null && match(s);
        var who = ((Vintagestory.API.Server.IServerWorldAccessor)world).LoadedEntities.Values.OfType<EntityTownsperson>()
            .Where(e => e.TownId == town.Id && e.Alive && e != Person && e.Carry != null
                && e.Carry.Where(s => !s.Empty && spare(s.Itemstack)).Sum(s => s.StackSize) >= WorthFetching)
            .OrderBy(e => e.Pos.SquareDistanceTo(from)).FirstOrDefault();
        if (who == null) return null;
        bool near = who.Pos.SquareDistanceTo(from) <= LenderReach * LenderReach
            && who.Pos.HorDistanceTo(new Vec3d(town.Center.X, town.Center.Y, town.Center.Z)) <= LenderFromHome;
        var at = who.Pos.AsBlockPos;
        var cell = near ? new BlockCoord(at.X, at.Y, at.Z) : Here();
        lenders[cell] = who;
        return cell;
    }

    /// <summary>Whoever was to lend is no longer where the walk is heading.</summary>
    private bool LenderGone() => lenders.TryGetValue(target, out var who)
        && who.Pos.SquareDistanceTo(new Vec3d(target.X + 0.5, target.Y, target.Z + 0.5)) > 36;

    /// <summary>Takes from the chest at the target, or from the person lending, wherever they are by now; how many came.</summary>
    private int Collect(EntityTownsperson tp, System.Func<ItemStack, bool> match, int many)
    {
        if (!lenders.TryGetValue(target, out var who)) return TownStorage.Take(world, target, tp.Carry!, match, many);
        lenders.Remove(target);
        // Not from someone unloaded: what was taken would still be in their bag when they came back
        if (!who.Alive || who.Carry == null || !((Vintagestory.API.Server.IServerWorldAccessor)world).LoadedEntities.ContainsKey(who.EntityId)) return 0;
        int got = 0;
        foreach (var slot in who.Carry.Where(s => !s.Empty && s.Itemstack!.Collectible.Tool == null && match(s.Itemstack)).ToList())
        {
            int before = slot.StackSize;
            var taken = slot.TakeOut(Math.Min(many - got, before));
            if (taken == null || taken.StackSize == 0) continue;
            int moving = taken.StackSize;
            TownStorage.GiveOrDrop(world, tp.Carry!, taken, entity.Pos.XYZ);
            got += moving;
            slot.MarkDirty();
            if (got >= many) break;
        }
        who.SaveCarry();
        if (got > 0) entity.Api.Logger.Notification("[VintageTowns] {0} took {1} item(s) for the building from {2}", entity.GetName(), got, who.GetName());
        return got;
    }

    private static bool IsRammed(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("rammed-");
    private static bool IsDoor(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path == "door-crude";
    private static bool IsCobble(ItemStack? s) => s?.Block?.Code is { Domain: "game" } c && c.Path.StartsWith("cobblestone-");

    private static bool IsPlank(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("plank-");

    private static int Held(EntityTownsperson tp, System.Func<ItemStack, bool> match) =>
        tp.Carry!.Where(s => !s.Empty && match(s.Itemstack)).Sum(s => s.StackSize);

    /// <summary>A wood this person holds enough planks of for one wall block, or null.</summary>
    private static string? PlankWood(IEnumerable<ItemSlot> slots) => slots.Where(s => !s.Empty && IsPlank(s.Itemstack))
        .GroupBy(s => s.Itemstack!.Collectible.Code.Path.Substring("plank-".Length))
        .FirstOrDefault(g => g.Sum(s => s.StackSize) >= WallPlan.PlanksPerBlock)?.Key;

    private bool Fetch(BlockCoord from, System.Func<ItemStack, bool> match, int count, string what)
    {
        wanted = match;
        wantedCount = count;
        return Go(Step.Fetch, from, lenders.TryGetValue(from, out var who) ? $"fetching {what} from {who.GetName()}" : $"fetching {what} from storage at {from}");
    }

    private BlockCoord Here() => new((int)System.Math.Floor(entity.Pos.X), (int)System.Math.Floor(entity.Pos.Y), (int)System.Math.Floor(entity.Pos.Z));

    /// <summary>The next move towards a wall block in hand: planks of one wood first, then rammed earth, else make rammed earth.</summary>
    private bool? GetWallBlock(TownData town, EntityTownsperson tp, Vec3d from)
    {
        // Planks: the pile first, then each chest, for a wood there is enough of
        var places = new List<BlockCoord>();
        if (town.Pile != null) places.Add(town.Pile.Chest);
        places.AddRange(town.Holdings.OrderBy(c => c.DistanceSq(from.X, from.Y, from.Z)));
        foreach (var place in places)
            if (TownStorage.Inventory(world, place) is { } inv && PlankWood(inv) is { } wood)
                return Fetch(place, s => s.Collectible.Code.Path == "plank-" + wood, 32, $"{wood} planks for the walls");
        if (Source(town, from, IsRammed) is { } rammed) return Fetch(rammed, IsRammed, 16, "rammed earth for the walls");
        if (Source(town, from, IsCobble) is { } cobbled) return Fetch(cobbled, IsCobble, 16, "cobblestone for the walls");
        foreach (var rock in Masonry.Rocks)   // stone and clay already in the bag
            if (Recipes.Find("cobble-" + rock) is { } inBag && TownCrafting.Ready(tp, inBag)) { making = inBag; return Go(Step.Make, Here(), "making cobblestone for the walls"); }

        var recipe = Recipes.Find("rammed")!;
        if (TownCrafting.Ready(tp, recipe)) { making = recipe; return Go(Step.Make, Here(), "ramming earth for the walls"); }
        if (Source(town, from, RoadWork.IsEarth) is { } earth) return Fetch(earth, RoadWork.IsEarth, EarthCarried, "packed earth to ram for the walls");
        // With raised plots to fill, the soil goes to them and the walls are stone (decision 633)
        return (town.SoilPlots.Count == 0 ? PackSoil(town, tp, from) : null) ?? GetStone(town, tp, from);
    }

    /// <summary>No planks and no soil: stones and clay for cobblestone (decision 631). Null when there is not enough of both.</summary>
    private bool? GetStone(TownData town, EntityTownsperson tp, Vec3d from)
    {
        if (Masonry.RockFor(TownCrafting.Held(world, town, tp)) is not { } rock) return null;
        System.Func<ItemStack, bool> stone = s => IsGame(s, "stone-" + rock), clay = s => IsGame(s, "clay-");
        if (Held(tp, stone) < Masonry.StonesEach)
            return Source(town, from, stone) is { } heap ? Fetch(heap, stone, 32, $"{rock} stones for the walls") : null;
        if (Source(town, from, clay) is { } lump) return Fetch(lump, clay, 4, "clay to bed the stones in");
        // None stored and none to dig near home: the town is let off the mortar (decision 644)
        if (Mod is { Config.FreeMortar: true, Areas: { } areas } && !ClayDig.AnyForTown(world, areas, town)
            && Recipes.DryCobble(rock) is var dry && TownCrafting.Ready(tp, dry))
        {
            making = dry;
            return Go(Step.Make, Here(), "laying up cobblestone without clay");
        }
        ClayDig.AskForWalls(world, town);
        return null;
    }

    /// <summary>Packed earth from soil: pack what is carried, else fetch some. Null when there is no soil either.</summary>
    private bool? PackSoil(TownData town, EntityTownsperson tp, Vec3d from)
    {
        if (Held(tp, IsPackable) >= PackRecipe.Inputs[0].Quantity && TownCrafting.Ready(tp, PackRecipe))
            return Go(Step.Pack, Here(), "packing earth");
        if (Source(town, from, IsPackable) is { } dirt) return Go(Step.FetchSoil, dirt, $"fetching soil to pack at {dirt}");
        return null;
    }

    /// <summary>The next move towards a door in hand: take one, or fetch what it is made of and make it.</summary>
    private bool? GetDoor(TownData town, EntityTownsperson tp, Vec3d from)
    {
        if (Source(town, from, IsDoor) is { } ready) return Fetch(ready, IsDoor, 1, "a door");
        var recipe = Recipes.Find("door")!;
        if (TownCrafting.Ready(tp, recipe)) { making = recipe; return Go(Step.Make, Here(), "making a door"); }
        foreach (var (need, missing) in Recipes.Missing(recipe, TownCrafting.InBag(tp)))
            return Source(town, from, s => need.Matches(TownCrafting.CodeOf(s))) is { } source
                ? Fetch(source, s => need.Matches(TownCrafting.CodeOf(s)), Held(tp, s => need.Matches(TownCrafting.CodeOf(s))) + missing, "what a door is made of") : null;
        // Everything but the tool is in hand
        return Source(town, from, s => TownCrafting.IsTool(s, recipe.Tool!)) is { } tool
            ? Fetch(tool, s => TownCrafting.IsTool(s, recipe.Tool!), 1, "an axe to make the door") : null;
    }

    private static bool IsGame(ItemStack? s, string start) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith(start);

    /// <summary>The next move towards a thatch part or a bed in hand: take some ready made, else make it, making hay first if need be.</summary>
    private bool? GetPart(TownData town, EntityTownsperson tp, Vec3d from, Recipe recipe, System.Func<ItemStack, bool> ready, int count, string what)
    {
        if (Source(town, from, ready) is { } made) return Fetch(made, ready, count, what);
        return Make(town, tp, from, Recipes.Way(recipe, TownCrafting.Held(world, town, tp)));
    }

    private bool? Make(TownData town, EntityTownsperson tp, Vec3d from, Recipe recipe)
    {
        if (TownCrafting.Ready(tp, recipe)) { making = recipe; return Go(Step.Make, Here(), "making " + recipe.Name.ToLowerInvariant()); }
        foreach (var (need, missing) in Recipes.Missing(recipe, TownCrafting.InBag(tp)))
        {
            System.Func<ItemStack, bool> match = s => need.Matches(TownCrafting.CodeOf(s));
            if (Source(town, from, match) is { } source) return Fetch(source, match, Held(tp, match) + missing, "what " + recipe.Name.ToLowerInvariant() + " is made of");
            return Recipes.Find("hay") is { } hay && recipe.Id != hay.Id && need.Matches(hay.Code) ? Make(town, tp, from, hay) : null;
        }
        return null;
    }

    /// <summary>What is in the bag that the stage being built (floor, walls, then doors) does not use.</summary>
    private IEnumerable<ItemSlot> Unneeded(TownData town, EntityTownsperson tp)
    {
        var site = Mod!.SiteWork!;
        bool floor = site.Remaining(town).cells.Count > 0;
        bool walls = !floor && site.Shell(town).walls.Count > 0;
        var door = Recipes.Find("door")!;
        bool doors = !floor && !walls && site.Shell(town).doors.Count > 0;
        bool Needed(ItemStack s) =>
            floor ? RoadWork.IsEarth(s) || IsPackable(s)
            : walls ? IsPlank(s) || IsRammed(s) || RoadWork.IsEarth(s) || IsPackable(s) || IsCobble(s) || IsGame(s, "stone-") || IsGame(s, "clay-")
            : doors ? IsDoor(s) || TownCrafting.IsTool(s, door.Tool!) || door.Inputs.Any(i => i.Matches(TownCrafting.CodeOf(s)))
            : IsGame(s, "stick") || IsGame(s, "slantedroofing") || IsGame(s, "bed-hay-") || IsGame(s, "hay-") || IsGame(s, "drygrass") || IsGame(s, "thatch");
        return tp.Carry!.Where(s => !s.Empty && !Needed(s.Itemstack));
    }

    private bool Deliver(TownData town, Vec3d from, ItemSlot load)
    {
        if (TownStorage.FindNearestWithRoomFor(world, town, from, load) is not { } shelf) return Doing("carrying goods, but town storage is full", false);
        return Go(Step.Deliver, shelf, $"bringing what it dug to storage at {shelf}");
    }

    protected override bool Wants()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (JobToday(npc) != Jobs.Builder) return Why("not a builder");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        pace = PaceOf(npc);
        var tp = Person;
        lenders.Clear();
        if (Mod?.SiteWork is not { } site || tp?.Carry == null) return Why("not ready");

        var from = entity.Pos.XYZ;
        if (WindingDown)
        {
            var load = TownStorage.FirstWithPlace(world, town, from, tp.Carry.Where(s => !s.Empty));
            return load != null ? Deliver(town, from, load) : Doing("done working for the day", false);
        }
        // A full bag: what the work in hand has no use for goes back to storage, and only that (putting back everything looped)
        // With nowhere for any of it, building goes on: laying what is held makes room
        var spare = TownStorage.FirstWithPlace(world, town, from, Unneeded(town, tp));
        if (spare != null && tp.Carry.All(s => !s.Empty) && TownStorage.FindNearestWithRoomFor(world, town, from, spare) != null) return Deliver(town, from, spare);
        if (!site.HasWork(town)) return TownStorage.FirstWithPlace(world, town, from, tp.Carry.Where(s => !s.Empty)) is { } left ? Deliver(town, from, left) : Doing($"the {town.Site?.Building} is finished", false);

        string waiting;
        cell = null;
        wall = null;
        if (site.Remaining(town).cells.Count > 0)          // 1. level and floor
        {
            cell = site.Next(town, npc.Id, from, Held(tp, RoadWork.IsEarth));
            if (cell != null) return Go(Step.Lay, new BlockCoord(cell.Pos.X, cell.Ground + 1, cell.Pos.Z), $"going to floor the site at {new BlockCoord(cell.Pos.X, cell.Pos.Y, cell.Pos.Z)}");
            if (Source(town, from, RoadWork.IsEarth) is { } packed) return Go(Step.FetchEarth, packed, $"fetching packed earth for the floor at {packed}");
            if (PackSoil(town, tp, from) is { } packing) return packing;
            waiting = "waiting for soil or packed earth for the floor";
        }
        else if (site.Shell(town).walls.Count > 0)         // 2. walls, a layer at a time
        {
            bool inHand = PlankWood(tp.Carry) != null || Held(tp, IsRammed) > 0 || Held(tp, IsCobble) > 0;
            if (inHand)
            {
                wall = site.NextWall(town, npc.Id, from);
                if (wall != null) return Outside(town, Step.Wall, "going to build the wall");
                waiting = "waiting for others to finish this layer";
            }
            else if (GetWallBlock(town, tp, from) is { } getting) return getting;
            else waiting = "waiting for planks, soil for rammed earth, or stones and clay, for the walls";
        }
        else if (site.Shell(town).doors.Count > 0)         // 3. doors, after the walls, so nobody is shut in
        {
            var (at, faces) = site.NextDoor(town, npc.Id) ?? default;   // one that just failed waits its turn
            if (at == null) waiting = "waiting for the doorway to be clear";
            else if (Held(tp, IsDoor) > 0)
            {
                wall = at;
                doorFaces = faces;
                return Outside(town, Step.Door, "going to hang a door");
            }
            else if (GetDoor(town, tp, from) is { } getting) return getting;
            else waiting = "waiting for a door, or logs, sticks and an axe to make one";   // only with no door in the bag: a second fetch took nothing and looped
        }
        else if (site.Top(town).roof.Count > 0)            // 4. the roof, a row at a time, from outside
        {
            // Scaffolding first, if the town has sticks for it (decision 455)
            var missing = Nearest(site.ScaffoldMissing(town));
            System.Func<ItemStack, bool> isStick = s => IsGame(s, "stick");
            if (missing.Count > 0 && site.NextScaffold(missing, npc.Id) is { } place)
            {
                if (Held(tp, isStick) >= ScaffoldPlan.SticksPerBlock)
                {
                    if (ReachableStand(site.ScaffoldBeside(town, Anchor(missing, place)), place) is { } stand)
                    {
                        wall = place;
                        return Go(Step.Scaffold, stand, $"going to put up scaffolding at {new BlockCoord(place.X, place.Y, place.Z)}");
                    }
                    site.Skip(place);   // nowhere to do it from: another one next time
                }
                if (Source(town, from, isStick) is { } sticks)
                    return Fetch(sticks, isStick, System.Math.Min(64, missing.Count * ScaffoldPlan.SticksPerBlock), "sticks for scaffolding");
            }
            if (site.NextRoof(town, npc.Id, from) is not { } next) waiting = "waiting a moment to try the roof again";
            else
            {
                var piece = next.cell.Ridge ? "slantedroofingridge-thatch-" : "slantedroofing-thatch-";
                System.Func<ItemStack, bool> isPiece = s => IsGame(s, piece);
                if (Held(tp, isPiece) > 0)
                {
                    wall = next.pos;
                    roofCell = next.cell;
                    var up = fromGround.Contains(next.pos) ? null : site.ScaffoldStand(town, next.pos);
                    if (up != null && site.IsSkipped(up)) { fromGround.Add(next.pos); up = null; }   // that scaffold could not be climbed: from the ground, without trying again
                    standBy = up;
                    var by = up ?? site.RoofStandBy(town, next.pos);
                    return Go(Step.Roof, new BlockCoord(by.X, by.Y, by.Z), $"going to thatch the roof at {new BlockCoord(wall.X, wall.Y, wall.Z)}");
                }
                if (GetPart(town, tp, from, Recipes.Find(next.cell.Ridge ? "ridge" : "roof")!, isPiece, 16, "thatch roofing") is { } getting) return getting;
                waiting = "waiting for thatch, or dry grass for it, for the roof";
            }
        }
        else if (site.ScaffoldStanding(town) is { Count: > 0 } standing)   // the roof is on: the scaffolding comes down
        {
            standing = Nearest(standing);
            if (site.NextScaffold(standing, npc.Id) is { } down)
            {
                if (ReachableStand(site.ScaffoldBeside(town, Anchor(standing, down)), down) is { } stand)
                {
                    wall = down;
                    return Go(Step.Unscaffold, stand, $"going to take down scaffolding at {new BlockCoord(down.X, down.Y, down.Z)}");
                }
                site.Skip(down);
            }
            waiting = "waiting a moment to take the scaffolding down";
        }
        else                                               // 5. beds, from inside, down the middle
        {
            var (at, spot) = site.NextBed(town, npc.Id) ?? default;
            System.Func<ItemStack, bool> isBed = s => IsGame(s, "bed-hay-head-");
            if (at == null) waiting = "waiting a moment to try the beds again";
            else if (Held(tp, isBed) > 0)
            {
                wall = at;
                bedSpot = spot;
                return Go(Step.Bed, new BlockCoord(spot.StandX, at.Y, spot.StandZ), $"going to make up a bed at {new BlockCoord(at.X, at.Y, at.Z)}");
            }
            else if (GetPart(town, tp, from, Recipes.Find("bed")!, isBed, 8, "hay beds") is { } getting) return getting;
            else waiting = "waiting for hay beds, or dry grass for them";
        }
        if (spare != null) return Deliver(town, from, spare);
        return Doing(NoWork(waiting, Jobs.Builder), false);
    }

    /// <summary>
    /// Somewhere to work on <paramref name="at"/> from that there is a way to (decision 471): the usual spot if it can be walked
    /// to, else the nearest other within reach, inside or out. Null when there is none.
    /// </summary>
    private BlockCoord? ReachableStand(BlockPos usual, BlockPos at)
    {
        var first = new BlockCoord(usual.X, usual.Y, usual.Z);
        if (Mod?.Config.OwnPathfinder != true || Mod.Walkers is not { } walkers || walkers.StartOf(entity) is not { } from) return first;
        if (walkers.Plan(from, first).Found) return first;
        var spots = new List<BlockCoord>();
        for (int dx = -4; dx <= 4; dx++)
            for (int dz = -4; dz <= 4; dz++)
            {
                if (dx == 0 && dz == 0 || dx * dx + dz * dz > 16) continue;
                for (int y = at.Y; y >= at.Y - 5; y--)
                    if (walkers.Standable(at.X + dx, y, at.Z + dz)) { spots.Add(new BlockCoord(at.X + dx, y, at.Z + dz)); break; }
            }
        foreach (var spot in spots.OrderBy(s => System.Math.Abs(s.X - usual.X) + System.Math.Abs(s.Z - usual.Z)).Take(12))
            if (walkers.Plan(from, spot).Found) return spot;
        return null;
    }

    private BlockPos? standBy;

    /// <summary>Walk to the ground beside the wall, outside, and work on it from there.</summary>
    private bool Outside(TownData town, Step next, string activity)
    {
        var by = Mod!.SiteWork!.StandBy(town, wall!);
        standBy = by;
        return Go(next, new BlockCoord(by.X, by.Y, by.Z), $"{activity} at {new BlockCoord(wall!.X, wall.Y, wall.Z)}");
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        if (step is Step.Pack or Step.Make || Borrowing && LenderGone()) { reached = true; failed = false; return; }
        if (Placing && InReach()) { reached = true; failed = false; return; }   // near enough to build from here (decision 444)
        WalkTo(target, Placing ? 0.4f : 1.6f);   // building wants the spot itself, not somewhere near it
    }

    private bool Borrowing => step is Step.Fetch or Step.FetchEarth or Step.FetchSoil;

    private bool Arrived(double within) => reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    /// <summary>How far a builder can place a wall, door, roof or bed piece from: enough to do the roof from the ground with no scaffold.</summary>
    private const double Reach = 4.5;

    private bool Placing => step is Step.Wall or Step.Door or Step.Roof or Step.Bed or Step.Scaffold or Step.Unscaffold;

    /// <summary>Close enough to the block being placed, and not standing where it goes.</summary>
    private bool InReach() => wall != null && InReach(wall);

    private bool InReach(BlockPos wall)
    {
        double dx = wall.X + 0.5 - entity.Pos.X, dz = wall.Z + 0.5 - entity.Pos.Z, dy = wall.Y - entity.Pos.Y;
        // A ridge is six or more above the ground outside: the roof is reached higher and a little farther (decision 454)
        // A high wall over ground that drops away is a block out of the usual reach: once that has shown, it is reached as a roof is
        bool high = step == Step.Wall && fromGround.Contains(wall);
        double far = step == Step.Roof || high ? Reach + 1 : Reach;
        return dx * dx + dz * dz <= far * far && dy > -2 && dy < (high || step == Step.Roof && !CanClimbTo(wall) ? 9 : 6) && (step == Step.Unscaffold || Mod?.SiteWork?.Occupied(wall) == false);
    }

    /// <summary>How much of a usual block's work each further scaffold block of a batch takes.</summary>
    private const float BatchPace = 0.4f;

    private double Across(BlockPos p) => System.Math.Pow(p.X + 0.5 - entity.Pos.X, 2) + System.Math.Pow(p.Z + 0.5 - entity.Pos.Z, 2);

    private List<BlockPos> Nearest(List<BlockPos> blocks) => blocks.OrderBy(Across).ToList();

    /// <summary>
    /// Scaffolding is stood beside a few columns further along the same wall than the first one wanted, so that as much as
    /// possible is within reach from one spot.
    /// </summary>
    private BlockPos Anchor(List<BlockPos> blocks, BlockPos first) => blocks
        .Where(p => (p.X == first.X || p.Z == first.Z) && System.Math.Abs(p.X - first.X) + System.Math.Abs(p.Z - first.Z) <= 3)
        .OrderByDescending(Across).FirstOrDefault() ?? first;

    /// <summary>The next scaffold block that can be done without moving, or null to finish here.</summary>
    private BlockPos? NextInBatch(TownData town, string owner, EntityTownsperson tp)
    {
        if (Mod?.SiteWork is not { } site) return null;
        if (step == Step.Scaffold && Held(tp, s => IsGame(s, "stick")) < ScaffoldPlan.SticksPerBlock) return null;
        var left = step == Step.Scaffold ? site.ScaffoldMissing(town) : site.ScaffoldStanding(town);
        return site.NextScaffold(Nearest(left.Where(InReach).ToList()), owner);
    }

    private bool CanClimbTo(BlockPos roof) => !fromGround.Contains(roof) && Membership() is { } m && Mod?.SiteWork?.ScaffoldStand(m.town, roof) != null;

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
        // Gone from there, or no way to them: handed over without the rest of the walk
        bool handOver = Borrowing && lenders.ContainsKey(target) && (failed || LenderGone());
        if (failed && !handOver || tp?.Carry == null || m == null)
        {
            if (cell != null && m != null) Mod?.SiteWork?.Release(cell, m.Value.npc.Id);
            if (failed && wall != null && step == Step.Roof && !fromGround.Contains(wall))
            {
                fromGround.Add(wall);   // no way up: try from the ground
                if (standBy != null) Mod?.SiteWork?.SkipStand(standBy);
            }
            else if (failed && wall != null && Placing)
            {
                Mod?.SiteWork?.Skip(wall);   // no way to that spot: another one first
                if (step is Step.Wall or Step.Door && standBy != null) Mod?.SiteWork?.SkipStand(standBy);   // and from somewhere else next time
            }
            return false;
        }
        var (town, npc) = m.Value;

        switch (step)
        {
            case Step.Deliver:
            {
                if (!Arrived(2.5)) return true;
                // At night and when the work is done everything goes back; during work only what is not needed
                var load = WindingDown || Mod?.SiteWork?.HasWork(town) != true ? tp.Carry.Where(s => !s.Empty) : Unneeded(town, tp);
                int moved = TownStorage.DepositWhereItBelongs(world, town, target, load.ToList(), entity.Pos.XYZ);
                tp.SaveCarry();
                Doing($"delivered {moved} item(s) to storage at {target}", false);
                return false;
            }
            case Step.FetchEarth:
            case Step.FetchSoil:
            {
                if (!handOver && !Arrived(2.5)) return true;
                bool earthRun = step == Step.FetchEarth;
                System.Func<ItemStack, bool> match = earthRun ? RoadWork.IsEarth : IsPackable;
                int have = tp.Carry.Where(s => !s.Empty && match(s.Itemstack)).Sum(s => s.StackSize);
                int got = Collect(tp, match, Math.Max(0, EarthCarried - have));
                tp.SaveCarry();
                if (got == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;   // a full bag: not straight back for more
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
            case Step.Fetch:
            {
                if (!handOver && !Arrived(2.5)) return true;
                int got = Collect(tp, wanted, System.Math.Max(0, wantedCount - Held(tp, wanted)));
                tp.SaveCarry();
                if (got == 0) retryAfterMs = entity.World.ElapsedMilliseconds + 10_000;   // nothing to take, or no room: not again at once
                Doing(got == 0 ? $"could not take anything from storage at {target}; trying again shortly" : $"took {got} item(s) for the building", false);
                return false;
            }
            case Step.Make:
            {
                Work();
                workTime += dt * pace;
                if (workTime < workSeconds * 1.5f || making == null) return making != null;
                var (_, message) = TownCrafting.Craft(world, tp, making);
                tp.SaveCarry();
                Doing(message, false);
                return false;
            }
            case Step.Wall:
            case Step.Door:
            case Step.Roof:
            case Step.Bed:
            case Step.Scaffold:
            case Step.Unscaffold:
            {
                if (wall == null) return false;
                // From anywhere within reach, but never while standing where the block goes (that looped: refused, then picked again)
                if (!working)
                {
                    bool within = InReach();
                    if (!within && !reached) return true;
                    if (!within)
                    {
                        if (step is Step.Roof or Step.Wall && !fromGround.Contains(wall)) { fromGround.Add(wall); return false; }
                        Mod?.SiteWork?.Skip(wall);
                        Doing(Mod?.SiteWork?.Occupied(wall) == true ? "someone is in the way; trying again shortly" : "could not get to a good spot; trying another block", false);
                        return false;
                    }
                    Mod?.Walkers?.Cancel(entity);
                }
                Work();
                workTime += dt * pace;
                if (workTime < workSeconds) return true;
                bool up = step switch
                {
                    Step.Door => HangDoor(town, tp),
                    Step.Roof => LayPart(tp, roofCell!.Ridge ? "slantedroofingridge-thatch-" : "slantedroofing-thatch-", () => Mod!.SiteWork!.PlaceRoof(town, wall!, roofCell!)),
                    Step.Bed => LayPart(tp, "bed-hay-head-", () => Mod!.SiteWork!.PlaceBed(town, wall!, bedSpot!)),
                    Step.Scaffold => PutScaffold(tp),
                    Step.Unscaffold => TakeScaffold(tp),
                    _ => BuildWall(town, tp),
                };
                if (!up) Mod?.SiteWork?.Skip(wall);
                tp.SaveCarry();
                if (up && step is Step.Scaffold or Step.Unscaffold && NextInBatch(town, npc.Id, tp) is { } more)
                {
                    wall = more;
                    workTime = workSeconds * (1 - BatchPace);
                    return true;
                }
                Doing(!up ? "could not build there just now" : step switch { Step.Door => "hung a door", Step.Roof => "laid a piece of roof", Step.Bed => "made up a bed", Step.Scaffold => "put up scaffolding", Step.Unscaffold => "took down scaffolding", _ => "put up a wall block" }, false);
                return false;
            }
            default:
            {
                if (cell == null) return false;
                double fx = cell.Pos.X + 0.5 - entity.Pos.X, fz = cell.Pos.Z + 0.5 - entity.Pos.Z;   // beside the column, however deep its foundation
                if (!working && !((reached || fx * fx + fz * fz <= Reach * Reach) && System.Math.Abs(entity.Pos.Y - cell.Ground - 1) <= Grounds.Foundation + 1)) return true;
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

    /// <summary>One wall block from the bag: four planks of one wood, else a block of rammed earth.</summary>
    private bool BuildWall(TownData town, EntityTownsperson tp)
    {
        string? wood = PlankWood(tp.Carry!);
        var block = wood != null ? world.GetBlock(new AssetLocation("game:planks-" + wood + "-ud"))
            : tp.Carry!.FirstOrDefault(s => IsRammed(s.Itemstack) || IsCobble(s.Itemstack))?.Itemstack!.Block;
        if (block == null || Mod?.SiteWork?.PlaceWall(town, wall!, block) != true) return false;
        int left = wood != null ? WallPlan.PlanksPerBlock : 1;
        foreach (var slot in tp.Carry!.Where(s => !s.Empty && (wood != null ? s.Itemstack.Collectible.Code.Path == "plank-" + wood : s.Itemstack.Block == block)).ToList())
        {
            int take = System.Math.Min(left, slot.StackSize);
            slot.TakeOut(take);
            slot.MarkDirty();
            if ((left -= take) == 0) break;
        }
        return true;
    }

    private bool PutScaffold(EntityTownsperson tp)
    {
        if (Held(tp, s => IsGame(s, "stick")) < ScaffoldPlan.SticksPerBlock || Mod?.SiteWork?.PlaceScaffold(wall!) != true) return false;
        int left = ScaffoldPlan.SticksPerBlock;
        foreach (var slot in tp.Carry!.Where(s => !s.Empty && IsGame(s.Itemstack, "stick")).ToList())
        {
            int take = System.Math.Min(left, slot.StackSize);
            slot.TakeOut(take);
            slot.MarkDirty();
            if ((left -= take) == 0) break;
        }
        return true;
    }

    private bool TakeScaffold(EntityTownsperson tp)
    {
        if (Mod?.SiteWork?.RemoveScaffold(wall!) != true) return false;
        if (world.GetItem(new AssetLocation("game:stick")) is { } stick)
            TownStorage.GiveOrDrop(world, tp.Carry!, new ItemStack(stick, ScaffoldPlan.SticksPerBlock), entity.Pos.XYZ);
        return true;
    }

    /// <summary>Places something from the bag and uses one up.</summary>
    private bool LayPart(EntityTownsperson tp, string start, System.Func<bool> place)
    {
        var slot = tp.Carry!.FirstOrDefault(s => IsGame(s.Itemstack, start));
        if (slot == null || !place()) return false;
        slot.TakeOut(1);
        slot.MarkDirty();
        tp.SaveCarry();
        return true;
    }

    private bool HangDoor(TownData town, EntityTownsperson tp)
    {
        var slot = tp.Carry!.FirstOrDefault(s => IsDoor(s.Itemstack));
        if (slot == null || Mod?.SiteWork?.PlaceDoor(town, wall!, doorFaces, slot.Itemstack!) != true) return false;
        slot.TakeOut(1);
        slot.MarkDirty();
        return true;
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        working = false;
        base.FinishExecute(cancelled);
    }
}
