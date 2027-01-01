using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Core.Planning;
using VintageTowns.Integration.Crafting;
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

    private enum Step { Deliver, Gather, FetchCutter, FetchInputs, Craft, FetchHaul, ToPile, FetchTidy, SortChests, FetchChest, PlaceChest, FetchCrate, PlaceCrate, MoveChest, UpgradeChest, FetchRoot, PlantRoot }

    private readonly double bedtimeHour, wakeHour;
    /// <summary>The last hour before bed, and the night itself: time to put the bag away (decision 387).</summary>
    private bool WindingDown => !KeepsOvernight && Needs.IsSleepTime((world.Calendar.HourOfDay + 0.5) % 24.0, bedtimeHour, wakeHour);
    private readonly float workSeconds;
    private readonly string workAnimation;

    private Step step;
    private BlockCoord target;
    private GatherTarget? goal;
    private bool working;
    private float workTime;
    private List<string> workAnims = new();
    private Recipe? crafting;          // what is being made now (may be a step towards the wanted thing)
    private string craftingOrder = "";  // the standing order it counts towards, if any
    private int toolMadeDay = -1;       // the day this gatherer made a tool for the planner: one tool per day
    private bool craftingForDuty;
    private bool atBench;   // the making is walked to the workshop for
    private bool deliverNext;           // something was just made: take it to storage before anything else
    private string haulCode = "";       // goods being fetched from a chest for the building pile
    private int haulCount;
    private string tidyCode = "";      // goods taken from a chest, on their way to a storage area
    private const int TidyLoad = 64;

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
        if (npc.Child) return Chores(town, npc);
        string today = JobToday(npc);
        if (today != Jobs.Gatherer && today != Jobs.Crafter) return Why("not a gatherer or crafter");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        pace = PaceOf(npc);

        var mod = Mod;
        var tp = Person;
        if (mod?.Gathering == null || tp?.Carry == null) return Why("not ready");
        if (!mod.SelfCheck.IsAvailable("gatherer")) return Doing("can't work: gathering is disabled (see /vt selfcheck)", false);
        if (mod.Piles != null && mod.Piles.Carrying(npc.Id, tp) && town.Pile != null)    // goods for the building pile go to the pile first, even at night
        {
            step = Step.ToPile;
            target = town.Pile.Chest;
            return Doing($"carrying goods to the building pile at {target}", true);
        }
        if (WindingDown)
        {
            var leftover = tp.Carry.FirstOrDefault(s => !s.Empty);
            if (leftover != null && TownStorage.FindNearestWithRoomFor(world, town, entity.Pos.XYZ, leftover) is { } shelf)
            {
                step = Step.Deliver;
                target = shelf;
                return Doing($"emptying its bag for the night at {target}", true);
            }
            return Doing("done working for the day", false);
        }

        var from = entity.Pos.XYZ;
        if (tidyCode != "")
        {
            var load = tp.Carry.FirstOrDefault(s => !s.Empty && s.Itemstack.Collectible.Code.ToString() == tidyCode);
            tidyCode = "";
            if (load != null && TownStorage.FindNearestWithRoomFor(world, town, from, load) is { } place)
            {
                step = Step.Deliver;
                target = place;
                return Doing($"carrying goods to the storage area at {target}", true);
            }
        }
        // A crafter does the making and the chests; with one at work, gatherers leave that to them (decision 576)
        bool crafter = today == Jobs.Crafter;
        bool leaveCrafting = !crafter && CrafterAbout(town);
        bool full = tp.Carry.All(s => !s.Empty);
        string reason = "bag is full";
        bool foodFirst = !crafter && mod.Cover?.Override(npc.Id) == null && npc.DutyNeed == "food" && npc.DutyDay == (int)world.Calendar.TotalDays;   // food is today's need: gather food, nothing else
        // What a town can't do without, a first tool of a kind or room for its food, is one gatherer's errand whatever the day's work
        // (decisions 535 and 538). Keeping at it gathers all a thing is made of into one bag.
        bool noTool = Essential.Any(k => ToolsOf(town, k) == 0);
        bool chestDue = ChestMaker.StoreShort(world, town) && (town.FoodDaysNow >= 1 || ChestMaker.NoRoom(world, town));
        bool errand = !leaveCrafting && (noTool || chestDue) && !tp.Carry.All(s => !s.Empty)
            && mod.Reservations.TryReserve($"errand:{town.Id}", npc.Id, world.ElapsedMilliseconds, 10 * 60_000);
        // A builder with a roof waiting keeps thatching while there is food enough in store (decision 551)
        bool builds = mod.SiteWork?.IsBuilder(town, npc) == true, roofer = mod.Roofer(town, npc);
        if (errand || roofer) foodFirst = false;
        onErrand = errand;
        if (deliverNext && tp.Carry.Any(s => !s.Empty))
        {
            deliverNext = false;
            var shelf = TownStorage.FindNearestWithRoomFor(world, town, from, tp.Carry.First(s => !s.Empty));
            if (shelf != null)
            {
                step = Step.Deliver;
                target = shelf.Value;
                return Doing($"bringing what it made to storage at {target}", true);
            }
        }
        // Food first only while there is food to fetch; with none wanted, the rest of the work goes on (decision 487)
        GatherTarget? food = null;
        if (foodFirst && !full)
        {
            food = mod.Gathering.Find(town, npc.Id, entity, HandOrDummy, out reason, true, () => false, mod.FoodStock);
            if (food == null) foodFirst = false;
        }
        // One gatherer at a time goes for the reeds a chest wants before other work, or hauling and crafting crowd them out
        bool reeds = !leaveCrafting && ChestMaker.NeedsReeds(world, town, tp) && mod.Gathering.ReedsKnown(town);
        bool reedRun = reeds && mod.Reservations.TryReserve($"reeds:{town.Id}", npc.Id, world.ElapsedMilliseconds, 90_000);
        // A roof or beds waiting on grass: the idle builder and one gatherer keep at cutting it, food apart (decision 546)
        bool thatching = !crafter && !errand && !foodFirst && mod.SiteNeedsGrass(town)
            && (builds || mod.Reservations.TryReserve($"thatch:{town.Id}", npc.Id, world.ElapsedMilliseconds, 10 * 60_000));
        bool other = !foodFirst && !reedRun && !thatching;
        // A roof waiting on grass, and no knife this person can get at (the others have theirs in hand): one is made first
        needKnife = thatching && !full && !HasCutter(tp, from);
        if (needKnife && PlanCraft(town, npc, tp, from) is { } knifing) return knifing;
        needKnife = false;
        if (other && !crafter && PlanHaul(town, npc, tp, from) is { } hauling) return hauling;
        if (other && !leaveCrafting && PlanCrate(town, tp, from) is { } crating) return crating;
        if (other && !leaveCrafting && PlanChest(town, tp, from) is { } placing) return placing;
        if (other && !leaveCrafting && !full && PlanCraft(town, npc, tp, from) is { } making) return making;
        // With nothing to make, a crafter puts away what it has and lends a hand elsewhere; only an errand sends it gathering
        if (crafter && !errand && !reedRun)
        {
            var made = tp.Carry.FirstOrDefault(s => !s.Empty);
            if (made != null && TownStorage.FindNearestWithRoomFor(world, town, from, made) is { } shelf)
            {
                step = Step.Deliver;
                target = shelf;
                return Doing($"bringing what it made to storage at {target}", true);
            }
            return Doing(NoWork("nothing to make", Jobs.Crafter), false);
        }
        if (!foodFirst && PlanPlanting(town, npc, tp, from) is { } planting) return planting;
        bool sticksLacking = false, flintLacking = false;
        // On an errand, what it still lacks comes first: sticks for a tool, and sticks and grass where there are no reeds for a chest
        System.Func<GatherTarget, bool>? wanted1st = null;
        if (errand)
        {
            var have = TownCrafting.Held(world, town, tp);
            int sticks = have.GetValueOrDefault("game:stick");
            bool woven = chestDue && !mod.Gathering.ReedsKnown(town);
            bool wantSticks = noTool && sticks < 4 || woven && sticks < 16;
            sticksLacking = wantSticks;
            bool wantGrass = woven && have.GetValueOrDefault("game:drygrass") < 32;
            // A missing tool wants its flint, or a stone that can be knapped, as much as its stick (decision 562)
            bool wantStone = noTool && have.GetValueOrDefault("game:flint") + Bootstrap.ToolRocks.Sum(r => have.GetValueOrDefault("game:stone-" + r)) < 4;
            flintLacking = wantStone;
            bool Knappable(GatherTarget t) => t.Kind == GatherKind.Loose && world.BlockAccessor.GetBlock(t.Pos).Code?.Path is { } path
                && (path.StartsWith("looseflints") || path.StartsWith("loosestones-") && Bootstrap.ToolRocks.Contains(path.Split('-')[1]));
            if (wantSticks || wantGrass || wantStone)
                wanted1st = t => wantSticks && (t.Kind is GatherKind.Branch or GatherKind.Item || world.BlockAccessor.GetBlock(t.Pos).Code?.Path.StartsWith("loosestick") == true)
                                 || wantStone && Knappable(t)
                                 || wantGrass && t.Kind == GatherKind.Grass && GrassAllowed(town, tp, from);
        }
        if (thatching)
            wanted1st = t => t.Kind == GatherKind.Tule || t.Kind == GatherKind.Grass && GrassAllowed(town, tp, from);
        // The smith builds each charcoal pit with a little dry grass: with none in store, grass is cut first (decision 578)
        if (wanted1st == null && town.CharPit != null && town.CharLitDay == 0 && town.Npcs.Any(n => n.Job == Jobs.Smith) && HunterWork.Stored(world, town, s => SmithWork.Path(s) == "drygrass") < 4)
            wanted1st = t => t.Kind == GatherKind.Grass && GrassAllowed(town, tp, from);
        goal = full ? null : food ?? mod.Gathering.Find(town, npc.Id, entity, HandOrDummy, out reason, foodFirst, () => GrassAllowed(town, tp, from), mod.FoodStock, reeds, wanted1st);

        // Someone else's cuttings go to storage once there is enough for a few pieces of roof, where the builder can get at them
        if (thatching && !builds && goal != null
            && tp.Carry.Where(s => s.Itemstack?.Collectible?.Code?.Path is "drygrass" or "thatch").Sum(s => s.StackSize) >= 16)
        {
            mod.Gathering.Release(goal, npc.Id);
            goal = null;
        }

        var carried = tp.Carry.FirstOrDefault(s => !s.Empty && TownStorage.FindNearestWithRoomFor(world, town, from, s) != null)
            ?? tp.Carry.FirstOrDefault(s => !s.Empty);
        // A town with nowhere to store much keeps its makings in the bag until it has a chest
        if (carried != null && goal == null && !(town.Storage.Count == 0 && TownStorage.FindNearestWithRoomFor(world, town, from, carried) == null))
        {
            var dest = TownStorage.FindNearestWithRoomFor(world, town, from, carried);
            if (dest == null) return Doing("carrying what it gathered, but town storage is full", false);
            step = Step.Deliver;
            target = dest.Value;
            return Doing($"bringing what it gathered to storage at {target}", true);
        }
        // What is needed and not to hand is gone for further off, where it has been noted (decision 539)
        bool foodDay = !errand && !roofer && mod.Cover?.Override(npc.Id) == null && npc.DutyNeed == "food" && npc.DutyDay == (int)world.Calendar.TotalDays;
        SupplyKind[]? lacking =
            sticksLacking && !(goal?.Kind is GatherKind.Branch or GatherKind.Item) ? new[] { SupplyKind.Branches, SupplyKind.Sticks }
            : flintLacking && goal?.Kind != GatherKind.Loose ? new[] { SupplyKind.Flint }
            : reedRun && goal?.Kind != GatherKind.Reeds ? new[] { SupplyKind.Reeds }
            : foodDay && !(goal?.Kind is GatherKind.Berries or GatherKind.Mushroom) ? new[] { SupplyKind.Berries, SupplyKind.Mushroom }
            : null;
        if (!full && lacking != null && mod.Gathering.Seek(town, npc.Id, lacking, from) is { } setting)
        {
            if (goal != null) mod.Gathering.Release(goal, npc.Id);
            goal = null;
            return Doing(setting, false);
        }
        if (goal == null && foodFirst && PlanHaul(town, npc, tp, from) is { } idleHaul) return idleHaul;   // no food to be found: haul rather than stand about
        if (goal == null && PlanTidy(town, tp, from) is { } tidying) return tidying;   // last of all: chests into storage areas
        if (goal == null) return Doing(NoWork(reason, Jobs.Gatherer), false);

        if (goal.Kind is GatherKind.Grass or GatherKind.Tule && !GatherFinder.IsCutter(HandOrDummy.Itemstack))
        {
            if (tp.Carry.FirstOrDefault(s => GatherFinder.IsCutter(s.Itemstack)) is { } own && tp.RightHandItemSlot is { } hand)
            {
                Mod!.Gathering!.Release(goal, npc.Id);
                if (!hand.Empty) TownStorage.GiveOrDrop(world, tp.Carry, hand.TakeOutWhole(), entity.Pos.XYZ);
                hand.Itemstack = own.TakeOutWhole();
                hand.MarkDirty();
                own.MarkDirty();
                tp.SaveCarry();
                return Doing("took the knife out of its bag", false);
            }
            var cutter = TownStorage.FindNearest(world, town, from, s => GatherFinder.IsCutter(s));
            Mod!.Gathering!.Release(goal, npc.Id);
            goal = null;
            if (cutter == null) return Doing(NoWork("needs a knife or scythe from storage to cut grass, but there is none", Jobs.Gatherer), false);
            step = Step.FetchCutter;
            target = cutter.Value.storage;
            return Doing($"fetching a knife from storage at {target}", true);
        }

        step = Step.Gather;
        mod.Gathering.Bound(town, npc.Id, goal.Pos);
        // A branch is broken from the ground under it
        var walk = goal.Kind == GatherKind.Branch ? GatherFinder.StandUnder(world.BlockAccessor, goal.Pos) ?? goal.Pos : goal.Pos;
        target = new BlockCoord(walk.X, walk.Y, walk.Z);
        return Doing("going to gather " + goal, true);
    }

    /// <summary>
    /// A half grown child's light work (decision 648): sticks, stones and wild food from close to town taken to storage, and
    /// goods carried to the building pile. No tools, no making things and no trips out.
    /// </summary>
    private bool Chores(TownData town, NpcData npc)
    {
        var mod = Mod;
        var tp = Person;
        if (!Childhood.Helps(npc, (int)world.Calendar.TotalDays, (mod?.Config.ChildGrowsUpInYears ?? 0) * world.Calendar.DaysPerYear))
            return Why("too small for chores");
        if (mod?.Gathering == null || tp?.Carry == null) return Why("not ready");
        pace = Childhood.Pace;
        var from = entity.Pos.XYZ;
        if (mod.Piles != null && mod.Piles.Carrying(npc.Id, tp) && town.Pile != null)
        {
            step = Step.ToPile;
            target = town.Pile.Chest;
            return Doing($"carrying goods to the building pile at {target}", true);
        }
        bool working = !WindingDown && Childhood.WorkHours(world.Calendar.HourOfDay);
        int carried = tp.Carry.Sum(s => s.StackSize);
        goal = null;
        string none = "not working hours";
        if (working && carried < Childhood.ArmLoad && tp.Carry.Any(s => s.Empty))
            goal = mod.Gathering.Find(town, npc.Id, entity, HandOrDummy, out none, false, null, mod.FoodStock,
                only: t => t.Kind is GatherKind.Loose or GatherKind.Item or GatherKind.Berries or GatherKind.Mushroom
                    && Childhood.Near(town.Center, t.Pos.X, t.Pos.Z));
        if (goal != null)
        {
            step = Step.Gather;
            mod.Gathering.Bound(town, npc.Id, goal.Pos);
            target = new BlockCoord(goal.Pos.X, goal.Pos.Y, goal.Pos.Z);
            return Doing("helping: going to gather " + goal, true);
        }
        var load = tp.Carry.FirstOrDefault(s => !s.Empty);
        if (load != null && TownStorage.FindNearestWithRoomFor(world, town, from, load) is { } shelf)
        {
            step = Step.Deliver;
            target = shelf;
            return Doing($"helping: taking what it found to storage at {target}", true);
        }
        if (working && load == null && PlanHaul(town, npc, tp, from) is { } hauling) return hauling;
        if (working && load == null && PlanTidy(town, tp, from) is { } tidying) return tidying;
        return Why($"no chores just now: {none}");
    }

    private BlockCoord moveTo;
    private int wantTier;   // which tier to take from storage; 0 for any

    /// <summary>A reed chest to set down among the town's chests (decision 432): from the bag, or fetched from storage first.</summary>
    private bool? PlanCrate(TownData town, EntityTownsperson tp, Vec3d from)
    {
        static bool Crate(ItemStack? s) => s?.Block?.Code?.Path == "crate";
        if (tp.Carry!.FirstOrDefault(s => Crate(s.Itemstack)) != null)
        {
            if (SpoilWork.CrateSpot(world, town) is not { } spot) return null;   // otherwise it goes to storage
            deliverNext = false;
            step = Step.PlaceCrate;
            target = spot;
            return Doing($"going to set down a crate at {target}", true);
        }
        if (!tp.Carry!.Any(s => s.Empty) || !SpoilWork.CrateDue(world, town) || TownStorage.FindNearest(world, town, from, Crate) is not { } stored) return null;
        step = Step.FetchCrate;
        target = stored.storage;
        return Doing($"fetching a crate from storage at {target}", true);
    }

    private bool? PlanChest(TownData town, EntityTownsperson tp, Vec3d from)
    {
        // The shed is up: chests left outside are carried in (decision 484)
        if (ChestMaker.MoveDue(world, town) is { } move)
        {
            step = Step.MoveChest;
            target = move.from;
            moveTo = move.to;
            return Doing($"going to move a chest from {move.from} into the storage shed", true);
        }
        var inBag = tp.Carry!.FirstOrDefault(s => ChestMaker.TierOf(s.Itemstack) > 0);
        if (inBag != null)
        {
            // A better one than something standing goes in its place; otherwise it is set down where one more is wanted
            if (ChestMaker.UpgradeDue(world, town, ChestMaker.TierOf(inBag.Itemstack)) is { } worse)
            {
                deliverNext = false;
                step = Step.UpgradeChest;
                target = worse;
                return Doing($"going to replace the chest at {target} with a better one", true);
            }
            // A work building without its chest first; else one more where the stores are short (otherwise it goes to storage)
            var housed = HouseStores.Spot(world, town, tp.NpcId);
            if (housed == null && !ChestMaker.StoreShort(world, town) && !ChestMaker.ShedWantsChest(world, town)) return null;
            if ((housed ?? ChestMaker.Spot(world, town)) is not { } spot) return null;
            if (housed != null) HouseStores.Claim(world, town, spot, tp.NpcId);
            deliverNext = false;
            step = Step.PlaceChest;
            target = spot;
            return Doing($"going to set down a chest at {target}", true);
        }
        if (!tp.Carry!.Any(s => s.Empty)) return null;
        // The best spare one in storage that would replace something standing, else any spare when one more is wanted
        foreach (int tier in new[] { StorageTiers.Wood, StorageTiers.Vessel })
            if (ChestMaker.UpgradeDue(world, town, tier) != null
                && TownStorage.FindNearest(world, town, from, s => ChestMaker.TierOf(s) == tier) is { } better)
            {
                wantTier = tier;
                step = Step.FetchChest;
                target = better.storage;
                return Doing($"fetching a better chest from storage at {target}", true);
            }
        var waiting = HouseStores.Spot(world, town, tp.NpcId);
        if (!ChestMaker.StoreShort(world, town) && !ChestMaker.ShedWantsChest(world, town) && waiting == null
            || TownStorage.FindNearest(world, town, from, s => ChestMaker.TierOf(s) > 0) is not { } stored) return null;
        if (waiting is { } house) HouseStores.Claim(world, town, house, tp.NpcId);
        wantTier = 0;
        step = Step.FetchChest;
        target = stored.storage;
        return Doing($"fetching a chest from storage at {target}", true);
    }

    /// <summary>
    /// Whether there is something to make that the town can make now (an order, or a tool the planner wants), and the first move
    /// towards it. Null when there is nothing to make, or something is still missing that gathering must supply first.
    /// </summary>
    private bool? PlanCraft(TownData town, NpcData npc, EntityTownsperson tp, Vec3d from)
    {
        var orders = Mod?.CraftOrders;
        if (orders == null) return null;
        Mod?.Roads?.EnsureEarthOrder(town, orders);
        ChestMaker.EnsureOrder(world, town, tp, orders, Mod?.Gathering?.ReedsKnown(town) == false);
        SpoilWork.EnsureCrateOrder(world, town, tp, orders);
        TorchWork.EnsureOrder(world, town, orders);
        HunterWork.EnsureOrder(world, town, orders);
        ArmourWork.EnsureOrder(world, town, orders);
        GuardWork.EnsureOrder(world, town, orders);
        QuernWork.EnsureOrder(world, town, orders);
        TanningWork.EnsureOrder(world, town, orders);
        // The building's parts are made ahead only while there is a crafter; without one the builder makes them as before
        if (npc.Job == Jobs.Crafter || CrafterAbout(town)) SiteParts.EnsureOrders(world, town, Mod?.SiteWork, orders);
        else SiteParts.Clear(town, orders);
        Recipe? wanted = needKnife ? Recipes.Find("knife") : onErrand ? MissingTool(town, tp) : null;
        string orderId = "";
        // The first order that can be worked on now: one still waiting for its goods does not hold up the rest
        // Whoever is after a chest makes nothing else meanwhile: a torch or a spare tool would take its sticks and fill the bag
        var order = wanted != null ? null : orders.For(town).OrderBy(o => o.RecipeId.StartsWith("basket") ? 0 : 1).FirstOrDefault(o => orders.Free(town, o, npc.Id, world.ElapsedMilliseconds)
            && (!onErrand || o.RecipeId.StartsWith("basket") || o.RecipeId == "chest")
            && Recipes.Find(o.RecipeId) is { } r && TownCrafting.Doable(world, town, tp, r) != null);
        if (order != null) { wanted = Recipes.Find(order.RecipeId); orderId = order.RecipeId; }
        if (wanted == null && !onErrand && npc.DutyNeed.StartsWith("tool:") && npc.DutyDay == (int)world.Calendar.TotalDays && toolMadeDay != npc.DutyDay) wanted = Recipes.ForTool(npc.DutyNeed);
        var doable = wanted == null ? null : TownCrafting.Doable(world, town, tp, wanted);
        if (needKnife && doable == null) return null;   // no flint or stick for it: gather on
        if (doable == null)
        {
            // Nothing asked for that can be made now: top up the town's spare tools (decision 412)
            orderId = "";
            // With the stores full only the knife a woven chest needs is made: tools would have nowhere to go
            (wanted, doable) = !ChestMaker.StoreShort(world, town) ? SpareTool(town, npc, tp) : onErrand ? KnifeForGrass(town, tp, from) : (null, null);
        }
        if (wanted == null || doable == null) return null;
        crafting = doable;
        craftingOrder = doable.Id == orderId ? orderId : "";
        if (orderId != "") orders.Claim(town, orderId, npc.Id, world.ElapsedMilliseconds);
        craftingForDuty = orderId == "" && wanted.Id == doable.Id;

        if (TownCrafting.Ready(tp, doable))
        {
            step = Step.Craft;
            // A crafter makes it in the workshop, once there is one (decision 615)
            var bench = JobToday(npc) == Jobs.Crafter ? CraftHouse.Stand(world, town, npc.Id) : null;
            atBench = bench != null;
            target = bench ?? new BlockCoord((int)System.Math.Floor(entity.Pos.X), (int)System.Math.Floor(entity.Pos.Y), (int)System.Math.Floor(entity.Pos.Z));
            return Doing($"making {doable.Name}" + (atBench ? " in the workshop" : ""), true);
        }
        var fetch = TownCrafting.NextFetch(world, town, tp, doable);
        if (fetch == null) return null;
        step = Step.FetchInputs;
        target = fetch.Value;
        return Doing($"fetching what it needs for {doable.Name} from storage at {target}", true);
    }

    /// <summary>Whether someone is at the crafting today.</summary>
    private bool CrafterAbout(TownData town)
    {
        int day = (int)world.Calendar.TotalDays;
        return town.Npcs.Any(n => !n.Away && Helping.JobToday(n, day) == Jobs.Crafter && Mod?.Cover?.Override(n.Id) == null
            && Mod?.SiteWork?.IsBuilder(town, n) != true && !(Mod?.Config.PlannerAssignsJobs == true && Morale.IsOff(n, day, town.Rallying))
            && ((Vintagestory.API.Server.IServerWorldAccessor)world).LoadedEntities.TryGetValue(n.EntityId, out var e) && e.Alive);
    }

    private bool onErrand;

    /// <summary>The tools a town can't get going without, those that get it wood and food first.</summary>
    private static readonly string[] Essential = { "axe", "hoe", "shovel", "knife" };

    /// <summary>How many of a kind of tool the town has, stored, in hand or in a bag.</summary>
    private int ToolsOf(TownData town, string kind)
    {
        int n = 0;
        foreach (var at in town.Holdings)
            if (TownStorage.Inventory(world, at) is { } inv)
                n += inv.Count(s => TownCrafting.IsTool(s.Itemstack, kind));
        foreach (var other in ((Vintagestory.API.Server.IServerWorldAccessor)world).LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == town.Id && e.Alive))
            n += (TownCrafting.IsTool(other.RightHandItemSlot?.Itemstack, kind) ? 1 : 0) + (other.Carry?.Count(s => TownCrafting.IsTool(s.Itemstack, kind)) ?? 0);
        return n;
    }

    /// <summary>The first essential tool nobody has that can be made now.</summary>
    private Recipe? MissingTool(TownData town, EntityTownsperson tp) =>
        Essential.Where(k => ToolsOf(town, k) == 0).Select(Recipes.Find)
            .FirstOrDefault(r => r != null && TownCrafting.Doable(world, town, tp, r) != null);

    private (Recipe? wanted, Recipe? doable) KnifeForGrass(TownData town, EntityTownsperson tp, Vec3d from)
    {
        if (Mod?.Gathering?.ReedsKnown(town) == true || ToolsOf(town, "knife") >= 2 || GatherFinder.IsCutter(HandOrDummy.Itemstack) || tp.Carry!.Any(s => GatherFinder.IsCutter(s.Itemstack))
            || TownStorage.FindNearest(world, town, from, s => GatherFinder.IsCutter(s)) != null) return (null, null);
        return Recipes.Find("knife") is { } knife && TownCrafting.Doable(world, town, tp, knife) is { } doable ? (knife, doable) : (null, null);
    }

    /// <summary>Spare tools of each kind the town tries to keep lying in storage, on top of the ones people are holding.</summary>
    private const int SpareTools = 2;

    private static readonly string[] SpareKinds = { "axe", "shovel", "hoe", "knife", "spear", "bow" };

    /// <summary>The first kind of tool storage is short of that can be made now; one person at a time makes each kind, so they don't all make the same one.</summary>
    private (Recipe? wanted, Recipe? doable) SpareTool(TownData town, NpcData npc, EntityTownsperson tp)
    {
        var held = Mod?.CraftOrders is { } orders
            ? TownCrafting.Short(world, town, tp, orders.For(town).Select(o => Recipes.Find(o.RecipeId)).OfType<Recipe>()) : new HashSet<string>();
        foreach (var kind in SpareKinds)
        {
            int stored = 0;
            bool metal = false;
            foreach (var storage in town.Holdings)   // the racks too, or spares are made to fill them
                if (TownStorage.Inventory(world, storage) is { } inv)
                    foreach (var s in inv.Where(s => TownCrafting.IsTool(s.Itemstack, kind)))
                    {
                        stored++;
                        metal |= ToolGrade.Metal(s.Itemstack!.Collectible.Code.Path);
                    }
            stored += tp.Carry!.Count(s => TownCrafting.IsTool(s.Itemstack, kind));
            // No flint spare beside one of metal: it would only be thrown out again (decision 636)
            if (metal || stored >= SpareTools || Recipes.Find(kind) is not { } recipe) continue;
            if (recipe.Inputs.Any(i => i.Patterns.Any(held.Contains))) continue;   // an order is waiting for the same goods
            if (TownCrafting.Doable(world, town, tp, recipe) is not { } doable) continue;
            if (Mod?.Reservations.TryReserve($"spare:{town.Id}:{kind}", npc.Id, world.ElapsedMilliseconds, 90_000) != true) continue;
            return (recipe, doable);
        }
        return (null, null);
    }

    private long plantAfterMs;

    private static bool IsRoot(ItemStack? s) => s?.Collectible?.Code is { Domain: "game", Path: "cattailroot" or "papyrusroot" };

    /// <summary>Water in a cattail bed with nothing planted in it, and ground under it.</summary>
    private BlockPos? Unplanted(TownData town)
    {
        var ba = world.BlockAccessor;
        foreach (var pit in town.PitReeds)
            foreach (var (x, z) in ReedFarm.Cells(pit.MinX, pit.MinZ, pit.MaxX, pit.MaxZ).Reverse())   // from the edge, where it can be reached
            {
                var p = new BlockPos(x, pit.FloorY, z);
                if (ba.GetChunkAtBlockPos(p) == null) continue;
                if (System.Math.Min(System.Math.Min(x - pit.MinX, pit.MaxX - x), System.Math.Min(z - pit.MinZ, pit.MaxZ - z)) > 2) continue;   // out of reach
                if (ba.GetBlock(p, BlockLayersAccess.Fluid).LiquidCode == "water" && ba.GetBlock(p, BlockLayersAccess.Solid).Id == 0
                    && ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) return p;
            }
        return null;
    }

    /// <summary>Roots go into the bed (decision 518): fetched from storage, then set in from the walkway.</summary>
    private bool? PlanPlanting(TownData town, NpcData npc, EntityTownsperson tp, Vec3d from)
    {
        if (town.PitReeds.Count == 0 || world.ElapsedMilliseconds < plantAfterMs || Unplanted(town) is not { } water) return null;
        if (Mod?.Reservations.TryReserve($"plant:{town.Id}", npc.Id, world.ElapsedMilliseconds, 60_000) != true) return null;
        if (!tp.Carry!.Any(s => IsRoot(s.Itemstack)))
        {
            if (!tp.Carry!.Any(s => s.Empty) || TownStorage.FindNearest(world, town, from, s => IsRoot(s)) is not { } roots) return null;
            step = Step.FetchRoot;
            target = roots.storage;
            return Doing($"fetching roots to plant from storage at {target}", true);
        }
        step = Step.PlantRoot;
        target = new BlockCoord(water.X, water.Y + 1, water.Z);
        return Doing($"going to plant cattails at {target}", true);
    }

    /// <summary>Plants what is carried in the open water within reach.</summary>
    private int PlantAround(EntityTownsperson tp)
    {
        var ba = world.BlockAccessor;
        int planted = 0;
        foreach (var pit in Membership()?.town.PitReeds ?? new List<PitStoreData>())
            foreach (var (x, z) in ReedFarm.Cells(pit.MinX, pit.MinZ, pit.MaxX, pit.MaxZ))
            {
                var p = new BlockPos(x, pit.FloorY, z);
                if (entity.Pos.HorDistanceTo(new Vec3d(x + 0.5, p.Y, z + 0.5)) > 3.5) continue;
                if (ba.GetBlock(p, BlockLayersAccess.Fluid).LiquidCode != "water" || ba.GetBlock(p, BlockLayersAccess.Solid).Id != 0) continue;
                if (tp.Carry!.FirstOrDefault(s => IsRoot(s.Itemstack)) is not { } slot) return planted;
                string kind = slot.Itemstack!.Collectible.Code.Path == "papyrusroot" ? "papyrus" : "coopersreed";
                if (world.GetBlock(new AssetLocation("game", $"tallplant-{kind}-water-harvested-free")) is not { BlockId: > 0 } plant) return planted;
                ba.SetBlock(plant.BlockId, p);
                slot.TakeOut(1);
                slot.MarkDirty();
                planted++;
            }
        return planted;
    }

    private static string TidyKey(TownData town) => $"tidy:{town.Id}";

    /// <summary>The first move of carrying goods from a chest to a storage area (decision 418); null when there is none to move.</summary>
    private bool? PlanTidy(TownData town, EntityTownsperson tp, Vec3d from)
    {
        if (!tp.Carry!.Any(s => s.Empty) || StorageStacks.NextToTidy(world, town, from) is not { } next)
        {
            // Nothing to carry off: sort the chests where they stand (decision 430)
            // One person tidies at a time
            if (Membership()?.npc.Id is not { } who || Mod?.Reservations is not { } held
                || held.IsTakenByOther(TidyKey(town), who, world.ElapsedMilliseconds)
                || ChestSorter.Next(world, town, from) is not { } messy) return null;
            held.TryReserve(TidyKey(town), who, world.ElapsedMilliseconds, 60_000);
            step = Step.SortChests;
            target = messy;
            return Doing($"going to tidy the chests at {target}", true);
        }
        step = Step.FetchTidy;
        target = next.chest;
        haulCode = next.code;
        return Doing($"going to fetch {next.code} from a chest for the storage area", true);
    }

    /// <summary>The first move of a haul to the building pile; null when there is nothing to carry or no room in the bag.</summary>
    private bool? PlanHaul(TownData town, NpcData npc, EntityTownsperson tp, Vec3d from)
    {
        if (!tp.Carry!.Any(s => s.Empty) || Mod?.Piles?.NextHaul(town, npc.Id, from) is not { } haul) return null;
        step = Step.FetchHaul;
        target = haul.chest;
        haulCode = haul.code;
        haulCount = haul.count;
        return Doing($"going to fetch {haul.count} {haul.code} for the building pile from storage at {target}", true);
    }

    /// <summary>Cut grass only with a knife or scythe at hand, and only while the town's store of dry grass is under its cap.</summary>
    private bool needKnife;

    private bool HasCutter(EntityTownsperson tp, Vec3d from) =>
        GatherFinder.IsCutter(HandOrDummy.Itemstack) || tp.Carry!.Any(s => GatherFinder.IsCutter(s.Itemstack))
        || Membership()?.town is { } town && TownStorage.FindNearest(world, town, from, s => GatherFinder.IsCutter(s)) != null;

    private bool GrassAllowed(TownData town, EntityTownsperson tp, Vec3d from)
    {
        if (!HasCutter(tp, from)) return false;
        int dry = 0;
        foreach (var storage in town.Storage)
            if (TownStorage.Inventory(world, storage) is { } inv)
                foreach (var slot in inv)
                    if (slot.Itemstack?.Collectible?.Code?.Path == "drygrass") dry += slot.StackSize;
        return dry < GatherFinder.DryGrassCap || Mod?.Piles?.WantsRaw(town, "game:drygrass") == true;   // the building pile can ask for more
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
        if (step == Step.Craft && !atBench) { reached = true; failed = false; return; }   // made where it stands
        WalkTo(target, 1.6f);
    }

    private bool Arrived(double within) =>
        reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    public override bool ContinueExecute(float dt)
    {
        var tp = Person;
        var npcId = Membership()?.npc.Id;
        if (failed && step == Step.Craft && atBench && Membership()?.town is { } away) CraftHouse.CannotReach(world, away);
        if (failed || tp?.Carry == null)
        {
            if (goal != null && npcId != null) Mod?.Gathering?.Release(goal, npcId);
            // Something that cannot be walked to is left alone by everyone for a while
            if (failed && step == Step.Gather && goal != null)
            {
                Mod?.Gathering?.ShunPatch(goal, 45 * 60_000);
                entity.Api.Logger.Notification("[VintageTowns] {0} could not get to {1}; leaving it for 45 minutes", entity.GetName(), goal);
            }
            if (failed && step == Step.PlantRoot) plantAfterMs = entity.World.ElapsedMilliseconds + 120_000;
            if (step == Step.FetchHaul && npcId != null) Mod?.Piles?.Unclaim(npcId);
            return false;
        }

        if (step == Step.FetchHaul)
        {
            if (!Arrived(2.5)) return true;
            int got = TownStorage.Take(world, target, tp.Carry, s => s.Collectible.Code.ToString() == haulCode, haulCount);
            tp.SaveCarry();
            if (npcId != null) Mod?.Piles?.Took(npcId, got);
            Doing(got > 0 ? $"took {got} {haulCode} from storage for the building pile" : $"found no {haulCode} to take", false);
            return false;
        }

        if (step == Step.FetchTidy)
        {
            if (!Arrived(2.5)) return true;
            int got = TownStorage.Take(world, target, tp.Carry, s => s.Collectible.Code.ToString() == haulCode, TidyLoad);
            tp.SaveCarry();
            if (got > 0) tidyCode = haulCode;
            else retryAfterMs = entity.World.ElapsedMilliseconds + 10_000;
            Doing(got > 0 ? $"took {got} {haulCode} from a chest for the storage area" : $"found no {haulCode} to take", false);
            return false;
        }

        if (step == Step.FetchRoot)
        {
            if (!Arrived(2.5)) return true;
            if (TownStorage.Take(world, target, tp.Carry, s => IsRoot(s), 16) == 0) retryAfterMs = entity.World.ElapsedMilliseconds + 30_000;
            tp.SaveCarry();
            Doing("took roots to plant", false);
            return false;
        }

        if (step == Step.PlantRoot)
        {
            if (!Arrived(3.0)) return true;
            int planted = PlantAround(tp);
            // Nothing in reach of where the walk ended: not tried again at once
            if (planted == 0) plantAfterMs = entity.World.ElapsedMilliseconds + 120_000;
            tp.SaveCarry();
            Doing($"planted {planted} cattail root(s)", false);
            return false;
        }

        if (step == Step.FetchChest)
        {
            if (!Arrived(2.5)) return true;
            if (Person?.Carry is { } bag)
            {
                TownStorage.Take(world, target, bag, s => wantTier == 0 ? ChestMaker.TierOf(s) > 0 : ChestMaker.TierOf(s) == wantTier, 1);
                Person.SaveCarry();
                Doing("took a chest from storage", false);
            }
            return false;
        }

        if (step == Step.PlaceChest)
        {
            if (!Arrived(2.5)) return true;
            if (Person?.Carry?.FirstOrDefault(s => ChestMaker.TierOf(s.Itemstack) > 0) is { } basket && Membership()?.town is { } home && entity.Api is Vintagestory.API.Server.ICoreServerAPI sapi)
            {
                bool placed = ChestMaker.Place(sapi, home, basket, target);
                Person.SaveCarry();
                Doing(placed ? $"set down a chest at {target}" : $"could not set the chest down at {target}", false);
            }
            return false;
        }

        if (step == Step.FetchCrate)
        {
            if (!Arrived(2.5)) return true;
            if (Person?.Carry is { } taking)
            {
                TownStorage.Take(world, target, taking, s => s.Block?.Code?.Path == "crate", 1);
                Person.SaveCarry();
                Doing("took a crate from storage", false);
            }
            return false;
        }

        if (step == Step.PlaceCrate)
        {
            if (!Arrived(2.5)) return true;
            if (Person?.Carry?.FirstOrDefault(s => s.Itemstack?.Block?.Code?.Path == "crate") is { } crate && Membership()?.town is { } own)
            {
                bool placed = SpoilWork.PlaceCrate(world, own, crate, target);
                Person.SaveCarry();
                Doing(placed ? $"set down a crate at {target}" : $"could not set the crate down at {target}", false);
            }
            return false;
        }

        if (step == Step.UpgradeChest)
        {
            if (!Arrived(2.5)) return true;
            if (Person?.Carry is { } bag && entity.Api is Vintagestory.API.Server.ICoreServerAPI up)
            {
                // The best one in the bag
                var best = bag.OrderByDescending(s => ChestMaker.TierOf(s.Itemstack)).First();
                var old = ChestMaker.Upgrade(up, best, target);
                if (old != null) TownStorage.GiveOrDrop(world, bag, old, entity.Pos.XYZ);
                else retryAfterMs = entity.World.ElapsedMilliseconds + 30_000;
                Person.SaveCarry();
                Doing(old != null ? $"replaced the chest at {target} with a better one" : $"could not replace the chest at {target}", false);
            }
            return false;
        }

        if (step == Step.MoveChest)
        {
            if (!Arrived(2.5)) return true;
            if (Membership()?.town is { } owner && entity.Api is Vintagestory.API.Server.ICoreServerAPI server)
                Doing(ChestMaker.Move(server, owner, target, moveTo) ? $"moved a chest into the shed at {moveTo}" : $"could not move the chest at {target}", false);
            return false;
        }

        if (step == Step.SortChests)
        {
            if (!Arrived(2.5)) return true;
            int sorted = Membership()?.town is { } mine ? ChestSorter.Sort(world, mine, target) : 0;
            if (Membership() is { } done) Mod?.Reservations.Release(TidyKey(done.town), done.npc.Id);
            Doing($"tidied the chests: {sorted} item(s) moved", false);
            return false;
        }

        if (step == Step.ToPile)
        {
            if (!Arrived(3.0)) return true;
            int moved = Membership()?.town is { } own && npcId != null ? Mod?.Piles?.Receive(own, tp, npcId) ?? 0 : 0;
            tp.SaveCarry();
            Doing($"put {moved} item(s) on the building pile", false);
            return false;
        }

        if (step == Step.Deliver)
        {
            if (!Arrived(2.5)) return true;
            int moved = Membership()?.town is { } own
                ? TownStorage.DepositWhereItBelongs(world, own, target, tp.Carry, entity.Pos.XYZ)
                : TownStorage.Deposit(world, target, tp.Carry);
            tp.SaveCarry();
            if (moved == 0) retryAfterMs = entity.World.ElapsedMilliseconds + 10_000;   // nothing went in: not again at once
            Doing($"delivered {moved} item(s) to storage at {target}", false);
            return false;
        }

        if (step == Step.FetchCutter)
        {
            if (!Arrived(2.5)) return true;
            TakeCutter(tp);
            return false;
        }

        if (step == Step.FetchInputs)
        {
            if (!Arrived(2.5)) return true;
            if (crafting != null)
            {
                int moved = TownCrafting.FetchInto(world, target, tp, crafting);
                tp.SaveCarry();
                Doing(moved > 0 ? $"took {moved} item(s) from storage for {crafting.Name}" : $"found nothing to take for {crafting.Name}", false);
            }
            return false;
        }

        if (step == Step.Craft && crafting != null)
        {
            if (!working)
            {
                if (atBench && !Arrived(2.2)) return true;
                pathTraverser.Stop();
                if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
                workAnims = AnimationUtil.Start(entity, workAnimation);
                working = true;
            }
            workTime += dt * pace;
            if (workTime < workSeconds * 2.5f) return true;

            var (ok, message) = TownCrafting.Craft(world, tp, crafting);
            if (ok)
            {
                if (craftingOrder != "" && Membership() is { } own) Mod?.CraftOrders?.Made(own.town, craftingOrder, own.npc.Id);
                deliverNext = true;
                if (craftingForDuty) toolMadeDay = (int)world.Calendar.TotalDays;
            }
            else entity.Api.Logger.Notification("[VintageTowns] {0}: {1}", entity.GetName(), message);
            Doing(message, false);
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
                // The root stays and regrows. Only the plant's own layer is read: in a pond the water is still there after the cut
                if (cut != null && ba.GetBlock(g.Pos, BlockLayersAccess.Solid).Id == 0) ba.SetBlock(cut.BlockId, g.Pos);
                // The town takes a spare root as it cuts, to plant more (decision 517)
                string root = reeds.Code.Path.Contains("papyrus") ? "papyrusroot" : "cattailroot";
                if (Membership()?.town is { } grower && HunterWork.Stored(world, grower, s => s?.Collectible?.Code?.Path == root) < ReedFarm.RootsWanted
                    && world.GetItem(new AssetLocation("game", root)) is { } spare)
                    TownStorage.GiveOrDrop(world, tp.Carry!, new ItemStack(spare), entity.Pos.XYZ);
                break;
            }

            case GatherKind.Grass:
            case GatherKind.Tule:
            {
                var hand = HandOrDummy;
                if (!GatherFinder.IsCutter(hand.Itemstack)) return "had no knife in hand; skipped the grass";
                int cut = 1;   // the knife wears with each plant cut
                var plant = ba.GetBlock(g.Pos);
                if (plant.Code?.Path.StartsWith("tallplant-") == true)
                {
                    // Cut with a knife the roots stay, as reeds are cut (decision 544)
                    var stubble = world.GetBlock(plant.CodeWithVariant("state", "harvested"));
                    ba.BreakBlock(g.Pos, null, 1f);
                    if (stubble != null && ba.GetBlock(g.Pos, BlockLayersAccess.Solid).Id == 0) ba.SetBlock(stubble.BlockId, g.Pos);
                }
                else cut = GatherFinder.CutPatch(world, ba, g.Pos);
                hand.Itemstack?.Collectible.DamageItem(world, entity, hand, System.Math.Max(1, cut), true);
                hand.MarkDirty();
                break;
            }

            case GatherKind.WildCrop:
                try { ba.BreakBlock(g.Pos, null, 1f); }
                catch (Exception e)
                {
                    entity.Api.Logger.Warning("[VintageTowns] Picking the wild crop at {0} failed: {1}", g.Pos, e.Message);
                    Mod.Gathering.Shun(g, 30 * 60_000);
                    return "couldn't pick the crop";
                }
                break;

            case GatherKind.Mushroom:
            case GatherKind.Loose:
            case GatherKind.Branch:   // by hand: the game gives a stick, and now and then a tree seed
                ba.BreakBlock(g.Pos, null, 1f);
                break;

            case GatherKind.Item:
                since = 0;
                break;
        }

        // An item is taken from where it lies, not from where the gatherer stands: it may be a few blocks in, among bushes
        var itemEntity = g.Kind == GatherKind.Item ? world.GetEntityById(g.EntityId) : null;
        var centre = g.Kind == GatherKind.Item ? itemEntity?.Pos.XYZ ?? entity.Pos.XYZ : around;
        int got = 0;
        Tally.Gained(world, "forage-" + g.Kind.ToString().ToLowerInvariant(), tp.Carry!,
            () => got = TownStorage.PickUp(world, tp.Carry!, centre, g.Kind == GatherKind.Item ? 1.5f : 3f, g.Kind == GatherKind.Item ? 2f : 3f, since));
        Mod.Gathering.Invalidate(Membership()!.Value.town);
        if (g.Kind == GatherKind.Item && got == 0)
        {
            // It could not be picked up: say why in the log, and leave it alone for a while rather than trying again every second
            string what = itemEntity is EntityItem ei ? $"{ei.Itemstack?.StackSize}x {ei.Itemstack?.Collectible?.Code}" : "gone";
            string bag = string.Join(", ", tp.Carry!.Where(s => !s.Empty).Select(s => $"{s.StackSize}x {s.Itemstack!.Collectible.Code}"));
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
