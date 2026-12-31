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
/// The woodcutter's working day, one step per run:
/// deliver carried goods to town storage, fetch an axe from storage if not holding one,
/// or walk to the nearest free tree, chop it down, collect what it drops and replant it.
/// Doesn't work during sleep hours. Lower priority than eating and sleeping, so those interrupt it.
/// </summary>
public class AiTaskTownWoodcutter : AiTaskTownBase
{
    public const string Code = "vintagetowns-woodcutter";

    private enum Step { Deliver, FetchAxe, Chop, Collect, Clear, FetchSeeds, Plant, FetchShears }

    /// <summary>How far a woodcutter can clear floating leaves from, in blocks (decision 391): they reach up into the crown with the axe.</summary>
    private const double LeafReach = 10.5;
    private Clutter? clutter;
    private int floatersCleared;
    private long clutterSince;

    /// <summary>Tree seeds the woodcutter keeps for replanting, however long the day or night (decision 390).</summary>
    private const int SeedsKept = 24;

    private static bool IsTreeSeed(ItemStack? s) => s?.Collectible?.Code?.Path.StartsWith("treeseed-") == true;

    /// <summary>What goes to storage: everything in the bag except the tree seeds kept for replanting (more than <see cref="SeedsKept"/> go too).</summary>
    private static IEnumerable<ItemSlot> Deliverable(EntityTownsperson tp)
    {
        int kept = 0;
        foreach (var slot in tp.Carry!)
        {
            if (slot.Empty || IsShears(slot.Itemstack)) continue;   // its shears stay with it
            if (IsTreeSeed(slot.Itemstack) && kept + slot.StackSize <= SeedsKept) { kept += slot.StackSize; continue; }
            yield return slot;
        }
    }

    private readonly int workRadius;
    private readonly bool spareResinTrees;
    private readonly double bedtimeHour, wakeHour;
    /// <summary>The last hour before bed, and the night itself: time to put the bag away (decision 387).</summary>
    private bool WindingDown => !KeepsOvernight && Needs.IsSleepTime((world.Calendar.HourOfDay + 0.5) % 24.0, bedtimeHour, wakeHour);
    private readonly float chopSecondsBase, chopSecondsPerLog, chopSecondsMax;
    private readonly string chopAnimation;

    /// <summary>Trees this woodcutter couldn't walk to, skipped until the given time (ms).</summary>
    private readonly System.Collections.Generic.Dictionary<string, long> unreachableUntil = new();
    private const long UnreachableSkipMs = 10 * 60_000;

    /// <summary>Where the last tree came down, and until when (ms) to go back for what it dropped.</summary>
    private BlockPos? lastFell;
    private long lastFellSince, collectUntil;
    private const long CollectForMs = 15 * 60_000;

    private Step step;
    private BlockCoord target;
    private BlockPos? treeBase;
    private bool chopping;
    private System.Collections.Generic.List<string> chopAnims = new();
    private float chopTime, chopNeeded, soundTime;

    private static readonly AssetLocation[] ChopSounds =
    {
        new("game:sounds/block/chop1"), new("game:sounds/block/chop2"), new("game:sounds/block/chop3"),
    };
    private static readonly AssetLocation FellSound = new("game:sounds/effect/treefell");

    public AiTaskTownWoodcutter(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        workRadius = taskConfig["workRadius"].AsInt(96);
        spareResinTrees = taskConfig["spareResinTrees"].AsBool(true);
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
        chopSecondsBase = taskConfig["chopSecondsBase"].AsFloat(3);
        chopSecondsPerLog = taskConfig["chopSecondsPerLog"].AsFloat(0.5f);
        chopSecondsMax = taskConfig["chopSecondsMax"].AsFloat(40);
        chopAnimation = taskConfig["chopAnimation"].AsString("hit");
    }

    private EntityTownsperson? Person => entity as EntityTownsperson;

    private ItemSlot? AxeSlot => Person?.RightHandItemSlot;

    private static bool IsAxe(ItemStack? stack) => stack?.Collectible.Tool == EnumTool.Axe;
    private static bool IsShears(ItemStack? stack) => stack?.Collectible.Tool == EnumTool.Shears;

    /// <summary>Records what the woodcutter is up to (shown by /vt town info) and logs it when debugging.</summary>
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
        if (JobToday(npc) != Jobs.Woodcutter) return Why("not a woodcutter");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        pace = PaceOf(npc);

        var mod = Mod;
        var tp = Person;
        if (mod?.Trees == null || tp?.Carry == null) return Why("not ready");
        if (!mod.SelfCheck.IsAvailable("woodcutter")) return Doing("can't work: woodcutting is disabled (see /vt selfcheck)", false);
        if (WindingDown)
        {
            var leftover = TownStorage.FirstWithPlace(world, town, entity.Pos.XYZ, Deliverable(tp));
            if (leftover != null && TownStorage.FindNearestWithRoomFor(world, town, entity.Pos.XYZ, leftover) is { } shelf)
            {
                step = Step.Deliver;
                target = shelf;
                return Doing($"emptying its bag for the night at {target}", true);
            }
            return Doing("done working for the day", false);
        }

        var from = entity.Pos.XYZ;

        // 1. Bring home what's being carried: when the bag is full, or nothing is left to pick up.
        var carried = TownStorage.FirstWithPlace(world, town, entity.Pos.XYZ, Deliverable(tp));
        var loose = FindLooseDrop();
        if (carried != null && (loose == null || tp.Carry.All(s => !s.Empty)))
        {
            var dest = TownStorage.FindNearestWithRoomFor(world, town, from, carried);
            if (dest == null) return Doing($"carrying {Describe(tp)}, but town storage is full", false);
            step = Step.Deliver;
            target = dest.Value;
            return Doing($"bringing {Describe(tp)} to storage at {target}", true);
        }

        // 2. Go back for what the last tree dropped that didn't fit in the bag.
        if (loose != null)
        {
            step = Step.Collect;
            var lp = loose.Pos.AsBlockPos;
            target = new BlockCoord(lp.X, lp.Y, lp.Z);
            return Doing($"picking up what the tree at {lastFell} dropped", true);
        }

        // 3. Get an axe.
        if (AxeSlot == null) return Doing("can't hold tools", false);
        // One already in the bag is taken up, not a second fetched
        if (!IsAxe(AxeSlot.Itemstack) && Person?.Carry?.FirstOrDefault(s => IsAxe(s.Itemstack)) is { } bagged)
        {
            var held = AxeSlot.Itemstack;
            AxeSlot.Itemstack = bagged.TakeOutWhole();
            bagged.Itemstack = held;
            bagged.MarkDirty();
            AxeSlot.MarkDirty();
            Person.SaveCarry();
        }
        if (!IsAxe(AxeSlot.Itemstack))
        {
            var axe = TownStorage.FindNearest(world, town, from, IsAxe);
            if (axe == null) return Doing(NoWork("needs an axe: put one in town storage", Jobs.Woodcutter), false);
            step = Step.FetchAxe;
            target = axe.Value.storage;
            return Doing($"fetching an axe from storage at {target}", true);
        }

        // Shears, if the town has any: leaves cut with them give far more sticks and seeds (decision 611)
        if (!tp.Carry.Any(s => IsShears(s.Itemstack)) && tp.Carry.Any(s => s.Empty) && TownStorage.FindNearest(world, town, from, IsShears) is { } shears)
        {
            step = Step.FetchShears;
            target = shears.storage;
            return Doing($"fetching shears from storage at {target}", true);
        }

        // Seeds go into the town's own grove before more is felled: there are only so many places in it
        if (PlanPlanting(town, npc.Id, tp, from) is { } planting) return planting;

        // 4. Find a tree.
        long now = world.ElapsedMilliseconds;
        var tree = mod.Trees.FindTreeFor(town, npc.Id, from, workRadius, spareResinTrees,
            b => mod.Trees.OutOfReach(b) || unreachableUntil.TryGetValue(TreeFinder.KeyOf(b), out long until) && until > now, out string reason);
        // With its fill of logs the town has no more felled, except what stands where it is building (decision 575)
        if (tree != null && !Discards.StorehouseRoom(world, town) && mod.SiteWork?.TreesInTheWay(town).Count is not > 0
            && Stockpile.Full(Discards.Held(world, town), "log-"))
            (tree, reason) = (null, "the town holds logs enough");
        if (tree == null)
        {
            // 5. No tree is ready: clear the forestry area of bushes, floating leaves and leftover logs (decision 391)
            clutter = mod.Clutter?.Find(town, npc.Id, from);
            if (clutter == null) return Doing(NoWork(reason + "; nothing left to clear either (bushes, floating leaves, leftover logs)", Jobs.Woodcutter), false);
            step = Step.Clear;
            target = mod.Clutter!.StandNear(clutter);
            return Doing($"going to clear {clutter}", true);
        }
        step = Step.Chop;
        treeBase = tree;
        target = new BlockCoord(tree.X, tree.Y, tree.Z);
        return Doing($"going to fell the tree at {target}", true);
    }

    private const int GroveSpacing = 4, SeedsTaken = 8;

    /// <summary>Planting up the town's own forestry area (decision 431): a free spot in it and a seed, from the bag or from storage.</summary>
    private bool? PlanPlanting(TownData town, string npcId, EntityTownsperson tp, Vintagestory.API.MathTools.Vec3d from)
    {
        if (GroveSpot(town, npcId) is not { } spot) return null;
        if (tp.Carry!.Any(s => IsTreeSeed(s.Itemstack)))
        {
            step = Step.Plant;
            treeBase = spot;
            target = new BlockCoord(spot.X, spot.Y, spot.Z);
            return Doing($"going to plant a tree at {target}", true);
        }
        if (!tp.Carry!.Any(s => s.Empty) || TownStorage.FindNearest(world, town, from, IsTreeSeed) is not { } seeds) return null;
        step = Step.FetchSeeds;
        target = seeds.storage;
        return Doing($"fetching tree seeds from storage at {target}", true);
    }

    /// <summary>The next empty place in the town's forestry areas, set out in rows.</summary>
    private BlockPos? GroveSpot(TownData town, string npcId)
    {
        var ba = world.BlockAccessor;
        long now = world.ElapsedMilliseconds;
        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Forestry).areas.Where(a => a.Planned))
            for (int z = area.MinZ + 2; z <= area.MaxZ - 1; z += GroveSpacing)
                for (int x = area.MinX + 2; x <= area.MaxX - 1; x += GroveSpacing)
                {
                    var p = new BlockPos(x, 1, z);
                    if (ba.GetChunkAtBlockPos(p) == null) continue;
                    p.Y = ba.GetTerrainMapheightAt(p) + 1;
                    var here = ba.GetBlock(p);
                    if (here.Id != 0 && (here.Replaceable < 6000 || here.IsLiquid()) || ba.GetBlock(p.DownCopy()).Fertility <= 0) continue;
                    bool grown = false;
                    for (int dx = -1; dx <= 1 && !grown; dx++)
                        for (int dz = -1; dz <= 1 && !grown; dz++)
                        {
                            var near = ba.GetBlock(p.AddCopy(dx, 0, dz)).Code?.Path ?? "";
                            grown = near.StartsWith("sapling-") || near.StartsWith("log-");
                        }
                    if (grown || unreachableUntil.TryGetValue(TreeFinder.KeyOf(p), out long until) && until > now) continue;
                    if (Mod?.Reservations.TryReserve("plant:" + TreeFinder.KeyOf(p), npcId, now, 60_000) != true) continue;
                    return p;
                }
        return null;
    }

    public override void StartExecute()
    {
        base.StartExecute();
        chopping = false;
        chopTime = 0;
        soundTime = 0;
        WalkTo(target, step == Step.Chop ? 2.0f : step == Step.Clear && clutter?.Kind == ClutterKind.Leaves ? 9f : 1.8f);
    }

    private bool Arrived(double within) =>
        reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    public override bool ContinueExecute(float dt)
    {
        if (failed)
        {
            if (step == Step.Chop && treeBase != null)
            {
                unreachableUntil[TreeFinder.KeyOf(treeBase)] = world.ElapsedMilliseconds + UnreachableSkipMs;
                Mod?.Trees?.CannotReach(treeBase);
                Mod?.Trees?.Shun(treeBase);
                Doing($"can't reach the tree at {target}; trying another", false);
            }
            if (step == Step.Plant && treeBase != null) unreachableUntil[TreeFinder.KeyOf(treeBase)] = world.ElapsedMilliseconds + UnreachableSkipMs;
            ReleaseTree();
            return false;
        }

        switch (step)
        {
            case Step.Deliver:
                if (!Arrived(2.5)) return true;
                Deliver();
                return false;

            case Step.Collect:
                if (!Arrived(2.0)) return true;
                if (Person?.Carry != null)
                {
                    int got = PickUpAround(Person, entity.Pos.XYZ, 4, 3, lastFellSince);
                    Person.SaveCarry();
                    Doing($"picked up {got} item(s)", false);
                }
                return false;

            case Step.FetchShears:
                if (!Arrived(2.5)) return true;
                if (Person?.Carry is { } shearsBag) { TownStorage.Take(world, target, shearsBag, s => IsShears(s), 1); Person.SaveCarry(); }
                return false;

            case Step.FetchAxe:
                if (!Arrived(2.5)) return true;
                TakeAxe();
                return false;

            case Step.FetchSeeds:
                if (!Arrived(2.5)) return true;
                if (Person?.Carry != null)
                {
                    int got = TownStorage.Take(world, target, Person.Carry, s => IsTreeSeed(s), SeedsTaken);
                    Person.SaveCarry();
                    Doing($"took {got} tree seed(s)", false);
                }
                return false;

            case Step.Plant:
                if (!Arrived(2.5)) return true;
                if (Person?.Carry?.FirstOrDefault(s => IsTreeSeed(s.Itemstack)) is { } seed && treeBase != null)
                {
                    string kind = seed.Itemstack!.Collectible.Code.Path.Substring("treeseed-".Length);
                    bool planted = Replant(Person, treeBase, kind);
                    if (!planted) unreachableUntil[TreeFinder.KeyOf(treeBase)] = world.ElapsedMilliseconds + UnreachableSkipMs;   // no sapling for that seed, or no room
                    Person.SaveCarry();
                    Doing(planted ? $"planted a {kind} at {target}" : $"could not plant at {target}", false);
                }
                return false;

            case Step.Clear:
                return ContinueClearing(dt);

            default:
                return ContinueChopping(dt);
        }
    }

    private bool ContinueClearing(float dt)
    {
        var mod = Mod;
        var tp = Person;
        var npcId = Membership()?.npc.Id;
        if (mod?.Clutter == null || clutter == null || tp?.Carry == null || npcId == null) return false;

        double reach = clutter.Kind == ClutterKind.Leaves ? LeafReach : 2.6;
        double dx = clutter.Pos.X + 0.5 - entity.Pos.X, dy = clutter.Pos.Y - entity.Pos.Y, dz = clutter.Pos.Z + 0.5 - entity.Pos.Z;
        if (!chopping)
        {
            if (!reached && dx * dx + dy * dy + dz * dz > reach * reach) return true;
            if (world.BlockAccessor.GetBlock(clutter.Pos).Id == 0) { mod.Clutter.Release(clutter, npcId); Doing("it was already gone", false); return false; }
            pathTraverser.Stop();
            if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
            chopAnims = AnimationUtil.Start(entity, chopAnimation);
            chopping = true;
            chopTime = 0;
            clutterSince = world.ElapsedMilliseconds;
            Doing($"clearing {clutter}", true);
        }
        entity.Pos.Yaw = (float)Math.Atan2(dx, dz);
        chopTime += dt * pace;
        if (chopTime < 2f) return true;

        var ba = world.BlockAccessor;
        var block = ba.GetBlock(clutter.Pos);
        string name = block.Code?.Path ?? "?";
        int broken = 0;
        var town = Membership()!.Value.town;
        if (clutter.Kind == ClutterKind.Leaves)
        {
            // The whole hanging clump comes down at once, top first, with fewer drops from each further leaf
            float mul = 0.6f;
            foreach (var p in mod.Clutter.Clump(town, clutter.Pos).OrderByDescending(p => p.Y))
            {
                if (ba.GetBlock(p).Id == 0) continue;
                ba.BreakBlock(p, null, mul);
                if (mul > 0.03f) mul *= 0.97f;
                broken++;
            }
        }
        else if (block.Id != 0) { ba.BreakBlock(clutter.Pos, null, 1f); broken = 1; }
        int got = PickUpAround(tp, new Vec3d(clutter.Pos.X + 0.5, clutter.Pos.Y + 0.5, clutter.Pos.Z + 0.5), 14, 20, clutterSince);
        tp.SaveCarry();
        mod.Clutter.Release(clutter, npcId);
        mod.Clutter.Invalidate(Membership()!.Value.town);
        lastFell = clutter.Pos.Copy();
        lastFellSince = clutterSince;
        collectUntil = clutterSince + CollectForMs;
        entity.Api.Logger.Notification("[VintageTowns] {0} cleared {1} ({2}): {4} block(s) in all; picked up {3} item(s)", entity.GetName(), clutter, name, got, broken);
        Doing($"cleared {clutter}", false);
        return false;
    }

    private bool ContinueChopping(float dt)
    {
        var mod = Mod;
        var npcId = Membership()?.npc.Id;
        if (mod?.Trees == null || treeBase == null || npcId == null) return false;

        if (!chopping)
        {
            if (!Arrived(3.0)) return true;
            var tree = mod.Trees.GetTree(Membership()?.town, treeBase, spareResinTrees, out string problem);
            if (tree == null)
            {
                Doing("tree no longer usable: " + problem, false);
                ReleaseTree();
                return false;
            }
            int logs = tree.Count(p => mod.Trees.IsLog(world.BlockAccessor.GetBlock(p)));
            int tier = Math.Max(1, AxeSlot?.Itemstack?.Collectible.ToolTier ?? 1);
            chopNeeded = Math.Min(chopSecondsMax, chopSecondsBase + chopSecondsPerLog * logs) / (1 + 0.25f * (tier - 1));

            pathTraverser.Stop();
            if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
            chopAnims = AnimationUtil.Start(entity, chopAnimation);
            chopping = true;
            Doing($"chopping the tree at {target} ({logs} logs, {chopNeeded:0}s)", true);
        }

        FaceTree();
        chopTime += dt * pace;
        soundTime += dt;
        if (soundTime >= 0.9f)
        {
            soundTime = 0;
            world.PlaySoundAt(ChopSounds[world.Rand.Next(ChopSounds.Length)],
                treeBase.X + 0.5, treeBase.Y + 0.5, treeBase.Z + 0.5, null, true, 24, 1);
            mod.Trees.Renew(treeBase, npcId);
        }

        if (chopTime < chopNeeded) return true;
        Fell();
        return false;
    }

    private void FaceTree()
    {
        if (treeBase == null) return;
        double dx = treeBase.X + 0.5 - entity.Pos.X;
        double dz = treeBase.Z + 0.5 - entity.Pos.Z;
        entity.Pos.Yaw = (float)Math.Atan2(dx, dz);
    }

    private void Fell()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var mod = Mod;
        var tp = Person;
        var m = Membership();
        if (mod?.Trees == null || tp?.Carry == null || treeBase == null || m == null) return;
        var (town, _) = m.Value;

        var tree = mod.Trees.GetTree(Membership()?.town, treeBase, spareResinTrees, out string problem, trimToThisTree: true);
        if (tree == null)
        {
            Doing("tree no longer usable: " + problem, false);
            ReleaseTree();
            return;
        }

        var ba = world.BlockAccessor;
        string? wood = ba.GetBlock(treeBase).Variant["wood"];
        long fellStart = world.ElapsedMilliseconds;
        var trim = mod.Trees.LastTrim;
        bool forBuilding = mod.Trees.IsInTheWay(town, treeBase);
        var set = new HashSet<BlockPos>(tree);
        int trunks = tree.Count(p => mod.Trees.IsLog(ba.GetBlock(p)) && !mod.Trees.IsLog(ba.GetBlock(p.DownCopy())));   // logs with no log under them: trunk bottoms and branch ends
        int bottoms = tree.Count(p => mod.Trees.IsLog(ba.GetBlock(p)) && !set.Contains(p.DownCopy()) && ba.GetBlock(p.DownCopy()).Id != 0 && !mod.Trees.IsLog(ba.GetBlock(p.DownCopy())));
        int minX = tree.Min(p => p.X), maxX = tree.Max(p => p.X), minY = tree.Min(p => p.Y), maxY = tree.Max(p => p.Y), minZ = tree.Min(p => p.Z), maxZ = tree.Max(p => p.Z);
        int logs = 0, top = treeBase.Y;

        // Break blocks the way the game's axe does: through BreakBlock (so leaves around get
        // their decay check and neighbours update), with fewer drops from each further leaf.
        // With shears every leaf is cut and yields in full, where an axe loses more of each further one
        var cutters = tp.Carry.FirstOrDefault(s => IsShears(s.Itemstack));
        float leavesMul = 1f, branchyMul = cutters != null ? 1f : 0.8f;
        int cut = 0;
        foreach (var p in tree.OrderByDescending(p => p.Y))
        {
            var block = ba.GetBlock(p);
            if (block.Id == 0) continue;
            bool isLeaves = block.BlockMaterial == EnumBlockMaterial.Leaves;
            bool isBranchy = block.Code.Path.Contains("branchy");
            if (mod.Trees.IsLog(block)) logs++;
            top = Math.Max(top, p.Y);

            ba.BreakBlock(p, null, isLeaves ? leavesMul : isBranchy ? branchyMul : 1f);

            if (isLeaves || isBranchy) cut++;
            if (cutters != null) continue;
            if (isLeaves && leavesMul > 0.03f) leavesMul *= 0.85f;
            if (isBranchy && branchyMul > 0.015f) branchyMul *= 0.7f;
        }
        if (cutters?.Itemstack != null && cut > 0)
        {
            cutters.Itemstack.Collectible.DamageItem(world, entity, cutters, Math.Max(1, cut / 27), true);
            cutters.MarkDirty();
        }

        // Leaves of the felled tree that a neighbour's crown had joined to are held up by nothing now: take them down with it
        var floaters = mod.Clutter?.FloatingLeavesIn(new BlockPos(minX - 6, minY - 1, minZ - 6), new BlockPos(maxX + 6, maxY + 6, maxZ + 6)) ?? new List<BlockPos>();
        float floaterMul = cutters?.Itemstack != null ? 1f : 0.4f;
        foreach (var p in floaters.OrderByDescending(p => p.Y))
        {
            ba.BreakBlock(p, null, floaterMul);
            if (cutters?.Itemstack == null && floaterMul > 0.03f) floaterMul *= 0.97f;
        }
        floatersCleared = floaters.Count;
        PickUpDrops(tp, treeBase, top, fellStart);
        GiveSeeds(tp, wood);
        LogFelling(tp, wood, tree, trim, trunks, bottoms, (minX, maxX, minY, maxY, minZ, maxZ), logs);
        lastFell = treeBase.Copy();
        lastFellSince = fellStart;
        collectUntil = fellStart + CollectForMs;
        world.PlaySoundAt(FellSound, treeBase.X + 0.5, treeBase.Y + 0.5, treeBase.Z + 0.5, null, false, 32, 1);

        var axe = AxeSlot;
        if (axe?.Itemstack != null)
        {
            axe.Itemstack.Collectible.DamageItem(world, entity, axe, Math.Max(1, logs), true);
            axe.MarkDirty();
        }

        bool replanted = !forBuilding && !mod.Trees.InField(town, treeBase) && wood != null && Replant(tp, treeBase, wood);
        tp.SaveCarry();
        mod.Trees.Invalidate(town);
        if (forBuilding) mod.SiteWork?.Invalidate(town);
        ReleaseTree();
        Doing($"felled a tree at {target}: {logs} logs{(replanted ? ", replanted" : "")}", false);
        DebugLog($"felling took {watch.ElapsedMilliseconds} ms for {tree.Count} blocks");
    }

    /// <summary>The extra seeds stop once the town holds this many of a kind, in the bag and storage together.</summary>
    private const int SeedStock = 16;

    /// <summary>A few seeds of the tree just felled, on top of what its leaves gave, while the town is short of them.</summary>
    private void GiveSeeds(EntityTownsperson tp, string? wood)
    {
        int extra = Mod?.Config.SeedsPerTree ?? 0;
        if (extra <= 0 || wood == null || Membership()?.town is not { } town) return;
        if (world.GetItem(new AssetLocation("game", $"treeseed-{wood}")) is not { } seed) return;
        int held = VintageTowns.Integration.Crafting.TownCrafting.Held(world, town, tp).GetValueOrDefault(seed.Code.ToString());
        extra = System.Math.Min(extra, SeedStock - held);
        if (extra <= 0) return;
        TownStorage.GiveOrDrop(world, tp.Carry!, new ItemStack(seed, extra), entity.Pos.XYZ);
        tp.SaveCarry();
    }

    /// <summary>
    /// One log line per felling, always on (decision 390): what went, what was left, and what was picked up, so floating leaves,
    /// trees cut as one and missing seeds can be traced. Leaves "left" are leaves of the same kind still standing around the felled
    /// tree, and "unsupported" are those with no log within 4 blocks in any direction (they should decay by themselves).
    /// </summary>
    private void LogFelling(EntityTownsperson tp, string? wood, List<BlockPos> tree, (int leavesFound, int leavesLeftOut, int woodBlocks) trim,
        int trunkEnds, int groundedLogs, (int minX, int maxX, int minY, int maxY, int minZ, int maxZ) box, int logs)
    {
        var ba = world.BlockAccessor;
        var mod = Mod!;
        int leavesCut = tree.Count - trim.woodBlocks, floating = 0, standing = 0;
        var near = new BlockPos(0, 0, 0);
        const int pad = 3;
        for (int x = box.minX - pad; x <= box.maxX + pad; x++)
            for (int y = box.minY - 1; y <= box.maxY + pad; y++)
                for (int z = box.minZ - pad; z <= box.maxZ + pad; z++)
                {
                    near.Set(x, y, z);
                    var b = ba.GetBlock(near);
                    if (b.BlockMaterial != EnumBlockMaterial.Leaves || b.Variant?["wood"] != wood && b.Code.Path.IndexOf(wood ?? "?", StringComparison.Ordinal) < 0) continue;
                    standing++;
                    if (standing > 600) continue;   // big crowns: count only, the support check is for ordinary trees
                    bool supported = false;
                    for (int dx = -4; dx <= 4 && !supported; dx++)
                        for (int dy = -4; dy <= 4 && !supported; dy++)
                            for (int dz = -4; dz <= 4 && !supported; dz++)
                                if (mod.Trees!.IsLog(ba.GetBlock(new BlockPos(x + dx, y + dy, z + dz)))) supported = true;
                    if (!supported) floating++;
                }
        int seeds = tp.Carry!.Where(s => s.Itemstack?.Collectible?.Code?.Path.StartsWith("treeseed-") == true).Sum(s => s.StackSize);
        int sticks = tp.Carry!.Where(s => s.Itemstack?.Collectible?.Code?.Path == "stick").Sum(s => s.StackSize);
        entity.Api.Logger.Notification(
            "[VintageTowns] Felled {0} at {1}: {2} logs, {3} leaves cut, {4} leaves of another tree left out of {5} the game found; area {6}x{7}x{8}; log ends without a log below {9}, of which on the ground {10}; " +
            "after: {11} {0} leaves still standing nearby, {12} of them with no log within 4 blocks; {15} floating leaves taken down with it; bag now has {13} tree seeds, {14} sticks",
            wood, new BlockCoord(treeBase!.X, treeBase.Y, treeBase.Z), logs, leavesCut, trim.leavesLeftOut, trim.leavesFound,
            box.maxX - box.minX + 1, box.maxY - box.minY + 1, box.maxZ - box.minZ + 1, trunkEnds, groundedLogs, standing, floating, seeds, sticks, floatersCleared);
    }

    /// <summary>Collects what the felled tree dropped (items spawned since <paramref name="since"/>) into the carry bag.</summary>
    private void PickUpDrops(EntityTownsperson tp, BlockPos treeBase, int top, long since)
    {
        double half = (top - treeBase.Y) / 2.0 + 2;
        var center = new Vec3d(treeBase.X + 0.5, treeBase.Y + half - 1, treeBase.Z + 0.5);
        PickUpAround(tp, center, 40, (float)half + 4, since);
    }

    /// <summary>Puts items lying around (spawned since <paramref name="since"/>) into the bag. Returns how many were taken.</summary>
    private int PickUpAround(EntityTownsperson tp, Vec3d center, float horRange, float vertRange, long since)
    {
        int taken = 0;
        var items = world.GetEntitiesAround(center, horRange, vertRange,
            e => e is EntityItem ei && ei.Alive && ei.itemSpawnedMilliseconds >= since);
        foreach (EntityItem item in items)
        {
            var source = new DummySlot(item.Itemstack);
            int before = source.StackSize;
            while (!source.Empty)
            {
                var target = tp.Carry!.GetBestSuitedSlot(source, null, null)?.slot;
                if (target == null || source.TryPutInto(world, target, source.StackSize) <= 0) break;
            }
            taken += before - source.StackSize;
            if (source.Empty) item.Die(EnumDespawnReason.PickedUp);
            else item.Itemstack = source.Itemstack; // bag full: the rest stays on the ground
        }
        return taken;
    }

    /// <summary>The nearest item still lying around the last felled tree, if it's worth going back for.</summary>
    private EntityItem? FindLooseDrop()
    {
        if (lastFell == null) return null;
        if (world.ElapsedMilliseconds > collectUntil) { lastFell = null; return null; }
        var center = new Vec3d(lastFell.X + 0.5, lastFell.Y + 2, lastFell.Z + 0.5);
        var items = world.GetEntitiesAround(center, 40, 12,
            e => e is EntityItem ei && ei.Alive && ei.itemSpawnedMilliseconds >= lastFellSince);
        var from = entity.Pos.XYZ;
        var nearest = items.OfType<EntityItem>().OrderBy(e => e.Pos.SquareDistanceTo(from)).FirstOrDefault();
        if (nearest == null) lastFell = null;
        return nearest;
    }

    /// <summary>Plants a sapling where the tree stood, using a matching tree seed it collected.</summary>
    private bool Replant(EntityTownsperson tp, BlockPos pos, string wood)
    {
        var ba = world.BlockAccessor;
        // Always replant (decision 391): the spot may hold something replaceable, like tall grass, and a seed is used up only if there is one
        var here = ba.GetBlock(pos);
        if (here.Id != 0 && here.Replaceable < 6000) return false;
        var ground = ba.GetBlock(pos.DownCopy());
        if (ground.Fertility <= 0) return false;

        var sapling = world.GetBlock(new AssetLocation("game", $"sapling-{wood}-free"));
        if (sapling == null || sapling.BlockId == 0) return false;
        var seedCode = new AssetLocation("game", $"treeseed-{wood}");
        var seedSlot = tp.Carry!.FirstOrDefault(s => s.Itemstack?.Collectible.Code.Equals(seedCode) == true);

        ba.SetBlock(sapling.BlockId, pos);
        if (sapling.EntityClass != null && ba.GetBlockEntity(pos) == null) ba.SpawnBlockEntity(sapling.EntityClass, pos);
        if (seedSlot != null) { seedSlot.TakeOut(1); seedSlot.MarkDirty(); }
        return true;
    }

    private void Deliver()
    {
        var tp = Person;
        if (tp?.Carry == null) return;
        int moved = Membership()?.town is { } own
            ? TownStorage.DepositWhereItBelongs(world, own, target, Deliverable(tp).ToList(), entity.Pos.XYZ)
            : TownStorage.Deposit(world, target, tp.Carry);
        tp.SaveCarry();
        Doing($"delivered {moved} item(s) to storage at {target}", false);
    }

    private void TakeAxe()
    {
        var hand = AxeSlot;
        var inv = TownStorage.Inventory(world, target);
        if (hand == null || inv == null || !hand.Empty && IsAxe(hand.Itemstack)) return;

        var axeSlot = inv.FirstOrDefault(s => IsAxe(s.Itemstack));
        if (axeSlot == null) return;

        // Whatever was in the hand goes into the carry bag (delivered back to storage later).
        if (!hand.Empty && Person?.Carry != null)
        {
            TownStorage.GiveOrDrop(world, Person.Carry, hand.TakeOutWhole(), entity.Pos.XYZ);
            Person.SaveCarry();
        }

        hand.Itemstack = axeSlot.TakeOutWhole();
        axeSlot.MarkDirty();
        hand.MarkDirty();
        Doing("took an axe from storage", false);
    }

    private void ReleaseTree()
    {
        var npcId = Membership()?.npc.Id;
        if (treeBase != null && npcId != null) Mod?.Trees?.Release(treeBase, npcId);
    }

    private static string Describe(EntityTownsperson tp)
    {
        var parts = tp.Carry!.Where(s => !s.Empty && !IsShears(s.Itemstack))
            .GroupBy(s => s.Itemstack!.GetName())
            .Select(g => $"{g.Sum(s => s.StackSize)} {g.Key}");
        return string.Join(", ", parts);
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, chopAnims);
        chopAnims.Clear();
        chopping = false;
        bool treeUnreachable = failed && step == Step.Chop;
        base.FinishExecute(cancelled);
        // An unreachable tree is skipped instead; no need to wait before trying the next one.
        if (treeUnreachable) retryAfterMs = 0;
    }
}
