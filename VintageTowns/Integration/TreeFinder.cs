using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Finds trees a town's woodcutters may fell: grown (not player-placed) trees on soil, within
/// the work radius, outside land claims, not part of a building, and not already claimed by
/// another woodcutter. Uses the game's own axe logic to find all blocks of a tree.
/// </summary>
public class TreeFinder
{
    private const long RescanAfterMs = 60_000;
    private const int Below = 12, Above = 24;
    private const long ReserveMs = 5 * 60_000;

    private readonly ICoreServerAPI api;
    private readonly GameIds ids;
    private readonly Reservations reservations;
    private readonly Dictionary<string, (long atMs, int radius, List<BlockPos> bases)> cache = new();
    private ItemAxe? axeLogic;

    public TreeFinder(ICoreServerAPI api, GameIds ids, Reservations reservations)
    {
        this.api = api;
        this.ids = ids;
        this.reservations = reservations;
    }

    private ItemAxe? AxeLogic => axeLogic ??= api.World.Items.OfType<ItemAxe>().FirstOrDefault();

    public static string KeyOf(BlockPos p) => $"tree:{p.X},{p.Y},{p.Z}";

    /// <summary>Trees standing where a town is building: felled before any others, resin or not.</summary>
    public System.Func<TownData, List<BlockPos>>? InTheWay { get; set; }

    private readonly Dictionary<string, long> shunned = new();

    /// <summary>Leaves a tree that could not be walked to out of the building work for ten minutes.</summary>
    public void Shun(BlockPos treeBase) => shunned[KeyOf(treeBase)] = api.World.ElapsedMilliseconds + 10 * 60_000;

    public bool Shunned(BlockPos treeBase) => shunned.TryGetValue(KeyOf(treeBase), out long until) && until > api.World.ElapsedMilliseconds;

    private const int TangleRadius = 8;
    private const long OutOfReachMs = 60 * 60_000;
    private readonly List<(int x, int z, long until)> outOfReach = new();

    /// <summary>A tree nobody could walk to: it and those round it are left by every woodcutter for an hour.</summary>
    public void CannotReach(BlockPos treeBase)
    {
        long now = api.World.ElapsedMilliseconds;
        outOfReach.RemoveAll(o => o.until < now);
        outOfReach.Add((treeBase.X, treeBase.Z, now + OutOfReachMs));
    }

    public bool OutOfReach(BlockPos treeBase) => outOfReach.Any(o => o.until > api.World.ElapsedMilliseconds
        && System.Math.Abs(o.x - treeBase.X) <= TangleRadius && System.Math.Abs(o.z - treeBase.Z) <= TangleRadius);

    public bool IsInTheWay(TownData town, BlockPos treeBase) => InTheWay?.Invoke(town).Contains(treeBase) == true;

    public void Invalidate(TownData town)
    {
        cache.Remove(town.Id);
        woodCache.Clear();
    }

    public bool IsLog(Block block) =>
        ids.IsBlockIn("naturalLogs", block) || ids.IsBlockIn("resinLogs", block) || ids.IsBlockIn("harvestedResinLogs", block);

    /// <summary>
    /// Picks the nearest usable tree and reserves it for <paramref name="owner"/>.
    /// Returns null with a human-readable reason if there's none.
    /// </summary>
    public BlockPos? FindTreeFor(TownData town, string owner, Vec3d from, int radius, bool spareResinTrees,
        System.Func<BlockPos, bool> skip, out string reason)
    {
        var clearing = InTheWay?.Invoke(town);
        bool site = clearing is { Count: > 0 };
        var bases = site ? clearing! : Candidates(town, radius);
        if (site) spareResinTrees = false;
        if (bases.Count == 0)
        {
            reason = "no trees " + (WorkAreas.Pair(town.Markers, WorkAreas.Forestry).areas.Count > 0
                ? "in the forestry area(s)"
                : $"outside the town within {radius} blocks (mark a forestry area with forestry markers)");
            return null;
        }

        long now = api.World.ElapsedMilliseconds;
        string lastProblem = "all nearby trees are taken by other woodcutters";
        foreach (var b in bases.OrderBy(b => b.DistanceSqTo(from.X, from.Y, from.Z)).Take(25))
        {
            if (reservations.IsTakenByOther(KeyOf(b), owner, now)) continue;
            if (skip(b))
            {
                lastProblem = "the nearest trees can't be reached";
                continue;
            }
            if (GetTree(town, b, spareResinTrees, out string problem) == null)
            {
                lastProblem = problem;
                continue;
            }
            reservations.TryReserve(KeyOf(b), owner, now, ReserveMs);
            reason = "";
            return b;
        }
        reason = "no usable trees: " + lastProblem;
        return null;
    }

    public void Renew(BlockPos treeBase, string owner) =>
        reservations.TryReserve(KeyOf(treeBase), owner, api.World.ElapsedMilliseconds, ReserveMs);

    public void Release(BlockPos treeBase, string owner) => reservations.Release(KeyOf(treeBase), owner);

    /// <summary>All blocks (logs and leaves) of the tree standing on <paramref name="treeBase"/>, or null if it may not be felled.</summary>
    /// <param name="trimToThisTree">Also drop blocks that belong to neighbouring trees (costlier; use when felling).</param>
    /// <param name="town">If given, resin trees inside the town's forestry areas are not spared: the player marked them for cutting.</param>
    public List<BlockPos>? GetTree(TownData? town, BlockPos treeBase, bool spareResinTrees, out string problem, bool trimToThisTree = false)
    {
        if (spareResinTrees && town != null && (InForestryArea(town, treeBase) || IsInTheWay(town, treeBase))) spareResinTrees = false;
        var ba = api.World.BlockAccessor;
        if (ba.GetChunkAtBlockPos(treeBase) == null)
        {
            problem = "the nearest trees are in unloaded areas";
            return null;
        }
        if (!ids.IsBlockIn("naturalLogs", ba.GetBlock(treeBase)))
        {
            problem = "the tree is gone";
            return null;
        }
        if (api.World.Claims.Get(treeBase)?.Length > 0 || town != null && Membership.InLot(town, treeBase.X, treeBase.Z))
        {
            problem = "trees are on claimed land";
            return null;
        }
        if (AxeLogic == null)
        {
            problem = "the game has no axe item to borrow tree logic from";
            return null;
        }

        // The tree's wood: every log and branch-leaf of the same kind joined to the trunk,
        // however high or far it reaches. Several trunk legs joined higher up are one tree.
        string? group = FellingGroup(ba.GetBlock(treeBase));
        if (group == null)
        {
            problem = "not a tree";
            return null;
        }
        var (allWood, complete) = CachedWood(treeBase, group);
        if (!complete)
        {
            // Never cut part of a tree: we couldn't see all of it (too big, or reaching into unloaded land).
            problem = "a tree there is too big or joined to trees out of reach, so it's left alone";
            return null;
        }
        var wood = OwnWood(allWood, treeBase);
        if (wood.Count == 0)
        {
            problem = "not a tree";
            return null;
        }

        var near = new BlockPos(0, 0, 0);
        foreach (var p in wood)
        {
            var block = ba.GetBlock(p);
            if (spareResinTrees && (ids.IsBlockIn("resinLogs", block) || ids.IsBlockIn("harvestedResinLogs", block)))
            {
                problem = $"nearby trees have resin and are left for resin harvest (e.g. {block.Code.Path} at {p.X}, {p.Y}, {p.Z}); mark a forestry area to have them cut";
                return null;
            }
            foreach (var face in BlockFacing.ALLFACES)
            {
                near.Set(p.X + face.Normali.X, p.Y + face.Normali.Y, p.Z + face.Normali.Z);
                if (ids.IsBlockIn("placedLogs", ba.GetBlock(near)))
                {
                    problem = "the tree touches a building (placed logs)";
                    return null;
                }
            }
        }

        // Leaves come from the game's own tree search, which may also reach into a neighbour's crown.
        var found = AxeLogic.FindTree(api.World, treeBase, out _, out _);
        var leaves = found.Where(p => !wood.Contains(p) && ba.GetBlock(p).BlockMaterial == EnumBlockMaterial.Leaves).ToList();
        int leavesFound = leaves.Count;
        if (trimToThisTree) leaves = KeepOwnLeaves(leaves, wood);
        if (trimToThisTree) LastTrim = (leavesFound, leavesFound - leaves.Count, wood.Count);

        problem = "";
        return wood.Concat(leaves).ToList();
    }

    /// <summary>For the felling log: the last felled tree's leaves found by the game's search, how many were left out as another tree's, and its wood blocks.</summary>
    public (int leavesFound, int leavesLeftOut, int woodBlocks) LastTrim { get; private set; }

    public static bool InForestryArea(TownData town, BlockPos pos) =>
        WorkAreas.Pair(town.Markers, WorkAreas.Forestry).areas.Any(a => !a.Planned && a.Contains(pos.X, pos.Z));   // resin trees are only cut where a player said so

    // Large enough for the game's biggest trees (an old kapok is ~13,000 wood blocks across ~30 blocks).
    private const int MaxTreeBlocks = 40000, MaxReach = 40, MaxHeight = 120;

    /// <summary>The block's tree-felling group without the leaf-variant digit prefix ("3oak" → "oak").</summary>
    private static string? FellingGroup(Block block)
    {
        string? g = block.Attributes?["treeFellingGroupCode"].AsString(null);
        return g?.TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
    }

    private bool IsWoodOf(Block block, string group) =>
        (IsLog(block) || block.Code?.Path.Contains("branchy") == true) && FellingGroup(block) == group;

    private readonly Dictionary<string, (long atMs, HashSet<BlockPos> wood, bool complete)> woodCache = new();

    /// <summary>Connected wood, remembered for a minute: searching a giant tree is costly and the woodcutter asks several times.</summary>
    private (HashSet<BlockPos> wood, bool complete) CachedWood(BlockPos treeBase, string group)
    {
        long now = api.World.ElapsedMilliseconds;
        string key = KeyOf(treeBase);
        if (woodCache.TryGetValue(key, out var c) && now - c.atMs < RescanAfterMs) return (c.wood, c.complete);
        if (woodCache.Count > 200) woodCache.Clear();
        var (wood, complete) = ConnectedWood(treeBase, group);
        woodCache[key] = (now, wood, complete);
        return (wood, complete);
    }

    /// <summary>How far apart (blocks, horizontally) trunk legs on the ground may be and still be one tree.</summary>
    private const int LegGap = 2;   // was 5: clumps of trees 3 to 5 apart were cut as one (2026-12-22 log: 4 trunks, 56 logs)

    /// <summary>Legs of one tree join within this many blocks above the ground.</summary>
    private const int LowJoinHeight = 4;   // was 8

    /// <summary>
    /// Neighbouring trees of the same kind can touch branches, joining their wood. Finds the
    /// trunks standing on the ground (legs within <see cref="LegGap"/> of each other are one trunk)
    /// and gives each block to the trunk it is nearest to along the wood. Returns this tree's part.
    /// </summary>
    private HashSet<BlockPos> OwnWood(HashSet<BlockPos> wood, BlockPos treeBase)
    {
        var ba = api.World.BlockAccessor;
        var below = new BlockPos(0, 0, 0);
        var grounded = wood.Where(p =>
        {
            if (!IsLog(ba.GetBlock(p))) return false;
            below.Set(p.X, p.Y - 1, p.Z);
            var b = ba.GetBlock(below);
            return !IsLog(b) && IsGround(b);
        }).ToList();
        if (!grounded.Any(g => g.Equals(treeBase))) grounded.Add(treeBase.Copy());
        if (grounded.Count <= 1) return wood;

        // Group grounded logs into trunks: legs of one tree stand close together AND their wood
        // joins low down. Two trees whose crowns touch higher up stay separate.
        var parent = Enumerable.Range(0, grounded.Count).ToArray();
        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        var index = new Dictionary<BlockPos, int>();
        for (int i = 0; i < grounded.Count; i++) index[grounded[i]] = i;
        for (int i = 0; i < grounded.Count; i++)
        {
            var start = grounded[i];
            int ceiling = start.Y + LowJoinHeight;
            var seen = new HashSet<BlockPos> { start };
            var low = new Queue<BlockPos>();
            low.Enqueue(start);
            while (low.Count > 0)
            {
                var p = low.Dequeue();
                if (index.TryGetValue(p, out int j) && j != i
                    && Math.Abs(p.X - start.X) <= LegGap && Math.Abs(p.Z - start.Z) <= LegGap)
                {
                    parent[Find(i)] = Find(j);
                }
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            var n = new BlockPos(p.X + dx, p.Y + dy, p.Z + dz);
                            if (n.Y > ceiling || !wood.Contains(n) || !seen.Add(n)) continue;
                            low.Enqueue(n);
                        }
            }
        }
        int ours = Find(grounded.FindIndex(g => g.Equals(treeBase)));
        if (Enumerable.Range(0, grounded.Count).All(i => Find(i) == ours)) return wood;

        // Spread out from every trunk at once along the wood; first to reach a block owns it.
        // Seeds start in a fixed order (by position), so a block halfway between two trunks goes to
        // the same tree whichever of the two is being felled: every block belongs to exactly one tree.
        var owner = new Dictionary<BlockPos, int>();
        var queue = new Queue<BlockPos>();
        foreach (var i in Enumerable.Range(0, grounded.Count)
            .OrderBy(i => grounded[i].X).ThenBy(i => grounded[i].Z).ThenBy(i => grounded[i].Y))
        {
            if (owner.ContainsKey(grounded[i])) continue;
            owner[grounded[i]] = Find(i);
            queue.Enqueue(grounded[i]);
        }
        while (queue.Count > 0)
        {
            var p = queue.Dequeue();
            int o = owner[p];
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        var n = new BlockPos(p.X + dx, p.Y + dy, p.Z + dz);
                        if (!wood.Contains(n) || owner.ContainsKey(n)) continue;
                        owner[n] = o;
                        queue.Enqueue(n);
                    }
        }
        return new HashSet<BlockPos>(wood.Where(p => owner.TryGetValue(p, out int o) && o == ours));
    }

    /// <summary>Logs and branchy leaves of <paramref name="group"/> connected (also diagonally) to the trunk.</summary>
    private (HashSet<BlockPos> wood, bool complete) ConnectedWood(BlockPos treeBase, string group)
    {
        var ba = api.World.BlockAccessor;
        var wood = new HashSet<BlockPos> { treeBase.Copy() };
        var queue = new Queue<BlockPos>();
        queue.Enqueue(treeBase.Copy());
        bool complete = true;

        while (queue.Count > 0)
        {
            if (wood.Count >= MaxTreeBlocks) { complete = false; break; }
            var p = queue.Dequeue();
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        var n = new BlockPos(p.X + dx, p.Y + dy, p.Z + dz);
                        if (wood.Contains(n)) continue;
                        // Crossing into a chunk that isn't loaded: we can't see the rest of the tree.
                        if ((n.X >> 5 != p.X >> 5 || n.Z >> 5 != p.Z >> 5 || n.Y >> 5 != p.Y >> 5) && ba.GetChunkAtBlockPos(n) == null)
                        {
                            complete = false;
                            continue;
                        }
                        if (!IsWoodOf(ba.GetBlock(n), group)) continue;
                        bool outside = n.Y < treeBase.Y - 8 || n.Y > treeBase.Y + MaxHeight
                            || Math.Abs(n.X - treeBase.X) > MaxReach || Math.Abs(n.Z - treeBase.Z) > MaxReach;
                        if (outside)
                        {
                            complete = false; // the wood goes on past what we search
                            continue;
                        }
                        wood.Add(n);
                        queue.Enqueue(n);
                    }
        }
        return (wood, complete);
    }

    /// <summary>
    /// Leaves of a neighbouring tree of the same kind are linked to ours through touching crowns.
    /// Each leaf belongs to the tree with the nearest log; leaves nearest to a log that isn't ours are dropped.
    /// </summary>
    private List<BlockPos> KeepOwnLeaves(List<BlockPos> leaves, HashSet<BlockPos> ourWood)
    {
        const int Reach = 5;
        if (leaves.Count == 0) return leaves;
        var ba = api.World.BlockAccessor;

        // Every log and branch around the tree, ours or not.
        var min = new BlockPos(leaves.Min(p => p.X) - Reach, leaves.Min(p => p.Y) - Reach, leaves.Min(p => p.Z) - Reach);
        var max = new BlockPos(leaves.Max(p => p.X) + Reach, leaves.Max(p => p.Y) + Reach, leaves.Max(p => p.Z) + Reach);
        var allWood = new List<BlockPos>();
        ba.WalkBlocks(min, max, (block, x, y, z) =>
        {
            if (IsLog(block) || block.Code?.Path.Contains("branchy") == true) allWood.Add(new BlockPos(x, y, z));
        });

        // Bucket wood into 4x4x4 cells so each leaf only checks wood nearby.
        var cells = new Dictionary<(int, int, int), List<BlockPos>>();
        foreach (var w in allWood)
        {
            var key = (w.X >> 2, w.Y >> 2, w.Z >> 2);
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<BlockPos>();
            list.Add(w);
        }

        return leaves.Where(p =>
        {
            BlockPos? nearest = null;
            long best = long.MaxValue;
            int cx = p.X >> 2, cy = p.Y >> 2, cz = p.Z >> 2;
            for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++)
                    for (int dz = -2; dz <= 2; dz++)
                    {
                        if (!cells.TryGetValue((cx + dx, cy + dy, cz + dz), out var list)) continue;
                        foreach (var w in list)
                        {
                            long ex = w.X - p.X, ey = w.Y - p.Y, ez = w.Z - p.Z;
                            long d = ex * ex + ey * ey + ez * ez;
                            if (d < best || d == best && ourWood.Contains(w)) { best = d; nearest = w; }
                        }
                    }
            return nearest == null || ourWood.Contains(nearest);
        }).ToList();
    }

    /// <summary>A farm or digging area: a tree there is in the way, and none is planted back.</summary>
    public bool InField(TownData town, BlockPos pos) => Fields(town).Any(a => a.Contains(pos.X, pos.Z));

    private static List<WorkArea> Fields(TownData town) =>
        WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas.Concat(WorkAreas.Pair(town.Markers, WorkAreas.Digging).areas).ToList();

    /// <summary>
    /// Where the town's woodcutters may cut: its forestry areas if it has any, otherwise its fields and the land
    /// between the planned town and <paramref name="radius"/>.
    /// </summary>
    public string DescribeWorkArea(TownData town, int radius)
    {
        var areas = WorkAreas.Pair(town.Markers, WorkAreas.Forestry).areas;
        return areas.Count > 0
            ? $"{areas.Count} forestry area(s)"
            : $"outside the planned town, up to {radius} blocks from its center (no forestry area marked)";
    }

    /// <summary>Bottom logs of grown trees standing on the ground where the town may cut (cached for a minute).</summary>
    public List<BlockPos> Candidates(TownData town, int radius)
    {
        long now = api.World.ElapsedMilliseconds;
        if (cache.TryGetValue(town.Id, out var c) && c.radius == radius && now - c.atMs < RescanAfterMs) return c.bases;

        var center = town.Center;
        var found = new List<BlockPos>();
        var areas = WorkAreas.Pair(town.Markers, WorkAreas.Forestry).areas;
        {
            foreach (var area in areas)
            {
                int lowY = Math.Min(area.CornerA.Y, area.CornerB.Y) - Below;
                int highY = Math.Max(area.CornerA.Y, area.CornerB.Y) + Above;
                CollectBases(new BlockPos(area.MinX, Math.Max(1, lowY), area.MinZ), new BlockPos(area.MaxX, highY, area.MaxZ),
                    (x, z) => true, found);
            }
        }
        // The town's own grove is added to the wild trees; an area a player marked takes their place
        if (areas.All(a => a.Planned))
        {
            // Not inside the planned town, where only what is in the way comes down (decision 533)
            int r2 = radius * radius;
            var inside = town.Layout is { Valid: true } data ? Core.Layout.TownLayout.FromData(data).Extent(2)
                : new Core.Layout.Rect(center.X - town.Radius, center.Z - town.Radius, town.Radius * 2 + 1, town.Radius * 2 + 1);
            var fields = Fields(town);
            CollectBases(new BlockPos(center.X - radius, Math.Max(1, center.Y - Below), center.Z - radius),
                new BlockPos(center.X + radius, center.Y + Above, center.Z + radius),
                (x, z) =>
                {
                    int dx = x - center.X, dz = z - center.Z, d2 = dx * dx + dz * dz;
                    return fields.Any(f => f.Contains(x, z)) || d2 <= r2 && !inside.Contains(x, z);
                }, found);
        }
        found = found.Distinct().ToList();   // the grove can lie in the ring too

        cache[town.Id] = (now, radius, found);
        return found;
    }

    /// <summary>Trunk bottoms within reach of a place, for a working camp.</summary>
    public List<BlockPos> BasesNear(BlockPos at, int reach)
    {
        var found = new List<BlockPos>();
        CollectBases(new BlockPos(at.X - reach, Math.Max(1, at.Y - Below), at.Z - reach), new BlockPos(at.X + reach, at.Y + Above, at.Z + reach), (x, z) => true, found);
        return found;
    }

    private void CollectBases(BlockPos min, BlockPos max, System.Func<int, int, bool> allowed, List<BlockPos> found)
    {
        var ba = api.World.BlockAccessor;
        var belowPos = new BlockPos(0, 0, 0);
        ba.WalkBlocks(min, max, (block, x, y, z) =>
        {
            if (!ids.IsBlockIn("naturalLogs", block) || !allowed(x, z)) return;
            belowPos.Set(x, y - 1, z);
            var below = ba.GetBlock(belowPos);
            if (IsLog(below) || !IsGround(below)) return;
            found.Add(new BlockPos(x, y, z));
        });
    }

    public static bool IsGround(Block block) =>
        block.Fertility > 0
        || block.BlockMaterial is EnumBlockMaterial.Soil or EnumBlockMaterial.Gravel or EnumBlockMaterial.Sand;
}
