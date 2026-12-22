using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

public enum ClutterKind { Bush, Leaves, Log }

public record Clutter(ClutterKind Kind, BlockPos Pos)
{
    public override string ToString() => Kind switch
    {
        ClutterKind.Bush => $"a bush at {new BlockCoord(Pos.X, Pos.Y, Pos.Z)}",
        ClutterKind.Leaves => $"floating leaves at {new BlockCoord(Pos.X, Pos.Y, Pos.Z)}",
        _ => $"a leftover log at {new BlockCoord(Pos.X, Pos.Y, Pos.Z)}",
    };
}

/// <summary>
/// What a woodcutter clears from the town's forestry areas when no tree is ready (decision 391): bushes and shrubs, leaf clumps
/// left floating after a neighbouring tree was felled, and logs with nothing under them. Read at most once a minute per town.
/// </summary>
public class ClutterFinder
{
    private readonly ICoreServerAPI api;
    private readonly GameIds ids;
    private readonly Reservations reservations;
    private readonly Dictionary<string, (long atMs, List<Clutter> list)> cache = new();
    private readonly Dictionary<string, HashSet<long>> floatingSets = new();

    /// <summary>A leaf this close to wood (in blocks, any direction) belongs to a tree; with none that close, and near the ground, it is part of a shrub.</summary>
    private const int ShrubGap = 2;

    /// <summary>A shrub starts with leaves up to this many blocks above the ground, and grows to leaves up to <see cref="ShrubTopHeight"/> above it.</summary>
    private const int ShrubSeedHeight = 3, ShrubTopHeight = 7;

    /// <summary>Leaves this far outside a forestry area still count: crowns hang over the edge.</summary>
    private const int Margin = 6;
    private const long RescanMs = 60_000, ReserveMs = 60_000;

    /// <summary>Leaves with no log or branch within this many blocks are floating: the crown they hung on is gone.</summary>
    public const int SupportRadius = 4;

    /// <summary>How far above and below the ground of the markers we look for floating things.</summary>
    private const int Above = 48, Below = 6;

    public ClutterFinder(ICoreServerAPI api, GameIds ids, Reservations reservations)
    {
        this.api = api;
        this.ids = ids;
        this.reservations = reservations;
    }

    public static string KeyOf(BlockPos p) => $"clutter:{p.X},{p.Y},{p.Z}";

    public void Invalidate(TownData town) => cache.Remove(town.Id);

    private static bool IsBush(Block b) =>
        b.Code?.Domain == "game" && (b.Code.Path.StartsWith("fruitingbush-") || b.Code.Path.Contains("shrub"));

    private bool IsWood(Block b) =>
        ids.IsBlockIn("naturalLogs", b) || ids.IsBlockIn("resinLogs", b) || ids.IsBlockIn("harvestedResinLogs", b)
        || b.Code?.Path.Contains("branchy") == true;

    private static long Pack(int x, int y, int z) => ((long)(x + 2_000_000) << 40) | ((long)(y + 4096) << 24) | (long)(z + 2_000_000 & 0xFFFFFF);

    /// <summary>Everything to clear in the town's forestry areas, or an empty list if none are marked.</summary>
    public List<Clutter> Scan(TownData town)
    {
        long now = api.World.ElapsedMilliseconds;
        if (cache.TryGetValue(town.Id, out var c) && now - c.atMs < RescanMs) return c.list;

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var ba = api.World.BlockAccessor;
        var result = new List<Clutter>();
        var leaves = new List<BlockPos>();
        var wood = new HashSet<long>();
        var woodList = new List<BlockPos>();
        var bounds = new List<(int minX, int maxX, int minZ, int maxZ)>();

        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Forestry).areas)
        {
            bounds.Add((area.MinX, area.MaxX, area.MinZ, area.MaxZ));
            int low = Math.Min(area.CornerA.Y, area.CornerB.Y);
            for (int x = area.MinX - SupportRadius; x <= area.MaxX + SupportRadius; x++)
                for (int z = area.MinZ - SupportRadius; z <= area.MaxZ + SupportRadius; z++)
                {
                    if (ba.GetChunkAtBlockPos(new BlockPos(x, low, z)) == null) continue;
                    int top = Math.Min(ba.GetRainMapHeightAt(x, z), low + Above);
                    for (int y = top; y >= low - Below; y--)
                    {
                        var pos = new BlockPos(x, y, z);
                        var block = ba.GetBlock(pos);
                        if (block.Id == 0) continue;
                        if (block.BlockMaterial == EnumBlockMaterial.Leaves && block.Code.Path.Contains("branchy") == false)
                            leaves.Add(pos);
                        if (IsWood(block)) { wood.Add(Pack(x, y, z)); woodList.Add(pos); }
                    }
                }
        }

        bool Inside(int x, int z) => bounds.Any(b => x >= b.minX && x <= b.maxX && z >= b.minZ && z <= b.maxZ);
        bool Near(int x, int z) => bounds.Any(b => x >= b.minX - Margin && x <= b.maxX + Margin && z >= b.minZ - Margin && z <= b.maxZ + Margin);

        // Leaves held up by wood nearby are fine: mark them by walking out from each log, then what is left is floating
        var supported = new HashSet<long>();
        foreach (var w in woodList)
            for (int dx = -SupportRadius; dx <= SupportRadius; dx++)
                for (int dy = -SupportRadius; dy <= SupportRadius; dy++)
                    for (int dz = -SupportRadius; dz <= SupportRadius; dz++)
                        supported.Add(Pack(w.X + dx, w.Y + dy, w.Z + dz));
        var floating = new HashSet<long>();
        foreach (var l in leaves)
            if (Near(l.X, l.Z) && !supported.Contains(Pack(l.X, l.Y, l.Z))) { result.Add(new Clutter(ClutterKind.Leaves, l)); floating.Add(Pack(l.X, l.Y, l.Z)); }

        // Shrubs (decision 393): leaf clumps close to the ground with no trunk or branch beside them. They are not held up by nothing
        // (a tree may stand nearby), but they are not a tree either, and the town wants the forestry area clear.
        var near2 = new HashSet<long>();
        foreach (var w in woodList)
            for (int dx = -ShrubGap; dx <= ShrubGap; dx++)
                for (int dy = -ShrubGap; dy <= ShrubGap; dy++)
                    for (int dz = -ShrubGap; dz <= ShrubGap; dz++)
                        near2.Add(Pack(w.X + dx, w.Y + dy, w.Z + dz));
        var leafSet = new HashSet<long>(leaves.Where(l => Near(l.X, l.Z)).Select(l => Pack(l.X, l.Y, l.Z)));
        int GroundY(BlockPos p) => ba.GetTerrainMapheightAt(p);
        var shrub = new HashSet<long>();
        var shrubQueue = new Queue<BlockPos>();
        foreach (var l in leaves)
        {
            long key = Pack(l.X, l.Y, l.Z);
            if (!Near(l.X, l.Z) || floating.Contains(key) || near2.Contains(key) || l.Y - GroundY(l) > ShrubSeedHeight) continue;
            shrub.Add(key);
            shrubQueue.Enqueue(l);
        }
        while (shrubQueue.Count > 0 && shrub.Count < 4000)
        {
            var p = shrubQueue.Dequeue();
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        var n = new BlockPos(p.X + dx, p.Y + dy, p.Z + dz);
                        long key = Pack(n.X, n.Y, n.Z);
                        if (!leafSet.Contains(key) || floating.Contains(key) || near2.Contains(key) || shrub.Contains(key) || n.Y - GroundY(n) > ShrubTopHeight) continue;
                        shrub.Add(key);
                        shrubQueue.Enqueue(n);
                    }
        }
        foreach (var l in leaves)
        {
            long key = Pack(l.X, l.Y, l.Z);
            if (!shrub.Contains(key)) continue;
            floating.Add(key);
            result.Add(new Clutter(ClutterKind.Leaves, l));
        }
        floatingSets[town.Id] = floating;

        // Logs with nothing under them (not on the ground, not on another log), and bushes
        foreach (var w in woodList)
        {
            if (!Inside(w.X, w.Z) || !ids.IsBlockIn("naturalLogs", ba.GetBlock(w))) continue;
            var below = ba.GetBlock(w.DownCopy());
            bool propped = below.Id != 0 && (IsWood(below) || below.SideSolid[BlockFacing.UP.Index] || below.BlockMaterial == EnumBlockMaterial.Leaves);
            if (!propped) result.Add(new Clutter(ClutterKind.Log, w));
        }
        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Forestry).areas)
        {
            int low = Math.Min(area.CornerA.Y, area.CornerB.Y);
            for (int x = area.MinX; x <= area.MaxX; x++)
                for (int z = area.MinZ; z <= area.MaxZ; z++)
                {
                    if (ba.GetChunkAtBlockPos(new BlockPos(x, low, z)) == null) continue;
                    int y = ba.GetTerrainMapheightAt(new BlockPos(x, low, z)) + 1;
                    for (int yy = y; yy <= y + 1; yy++)
                    {
                        var pos = new BlockPos(x, yy, z);
                        if (IsBush(ba.GetBlock(pos))) { result.Add(new Clutter(ClutterKind.Bush, pos)); break; }
                    }
                }
        }

        cache[town.Id] = (now, result);
        if (watch.ElapsedMilliseconds > 100)
            api.Logger.Notification("[VintageTowns] Scanning the forestry area for clutter took {0} ms ({1} leaves, {2} wood blocks, {3} things to clear)",
                watch.ElapsedMilliseconds, leaves.Count, woodList.Count, result.Count);
        return result;
    }

    /// <summary>
    /// Leaves in a box that no log or branch holds up (none within <see cref="SupportRadius"/> blocks): what a felled tree's neighbour
    /// leaves hanging in the air. The box is widened so wood just outside it still counts as support.
    /// </summary>
    public List<BlockPos> FloatingLeavesIn(BlockPos min, BlockPos max)
    {
        var ba = api.World.BlockAccessor;
        int r = SupportRadius;
        var leaves = new List<BlockPos>();
        var supported = new HashSet<long>();
        for (int x = min.X - r; x <= max.X + r; x++)
            for (int z = min.Z - r; z <= max.Z + r; z++)
            {
                if (ba.GetChunkAtBlockPos(new BlockPos(x, min.Y, z)) == null) continue;
                for (int y = Math.Max(0, min.Y - r); y <= max.Y + r; y++)
                {
                    var pos = new BlockPos(x, y, z);
                    var block = ba.GetBlock(pos);
                    if (block.Id == 0) continue;
                    if (IsWood(block))
                    {
                        for (int dx = -r; dx <= r; dx++)
                            for (int dy = -r; dy <= r; dy++)
                                for (int dz = -r; dz <= r; dz++)
                                    supported.Add(Pack(x + dx, y + dy, z + dz));
                    }
                    else if (block.BlockMaterial == EnumBlockMaterial.Leaves && x >= min.X && x <= max.X && z >= min.Z && z <= max.Z && y >= min.Y && y <= max.Y)
                        leaves.Add(pos);
                }
            }
        return leaves.Where(l => !supported.Contains(Pack(l.X, l.Y, l.Z))).ToList();
    }

    /// <summary>Every floating leaf joined to this one (touching, also diagonally): a whole hanging clump comes down in one go.</summary>
    public List<BlockPos> Clump(TownData town, BlockPos start)
    {
        var ba = api.World.BlockAccessor;
        var clump = new List<BlockPos>();
        if (!floatingSets.TryGetValue(town.Id, out var floating)) return new List<BlockPos> { start };
        var seen = new HashSet<long> { Pack(start.X, start.Y, start.Z) };
        var queue = new Queue<BlockPos>();
        queue.Enqueue(start);
        while (queue.Count > 0 && clump.Count < 2000)
        {
            var p = queue.Dequeue();
            clump.Add(p);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        var n = new BlockPos(p.X + dx, p.Y + dy, p.Z + dz);
                        long key = Pack(n.X, n.Y, n.Z);
                        if (!floating.Contains(key) || !seen.Add(key)) continue;
                        if (ba.GetBlock(n).BlockMaterial != EnumBlockMaterial.Leaves) continue;
                        queue.Enqueue(n);
                    }
        }
        return clump;
    }

    /// <summary>The nearest thing to clear, reserved for <paramref name="owner"/>. Bushes and logs first, then leaves; nearest first within each.</summary>
    public Clutter? Find(TownData town, string owner, Vec3d from)
    {
        long now = api.World.ElapsedMilliseconds;
        var ba = api.World.BlockAccessor;
        foreach (var c in Scan(town).OrderBy(c => c.Kind == ClutterKind.Leaves ? 1 : 0).ThenBy(c => from.SquareDistanceTo(c.Pos.X + 0.5, c.Pos.Y, c.Pos.Z + 0.5)))
        {
            if (reservations.IsTakenByOther(KeyOf(c.Pos), owner, now)) continue;
            if (ba.GetBlock(c.Pos).Id == 0) continue;   // already gone
            reservations.TryReserve(KeyOf(c.Pos), owner, now, ReserveMs);
            return c;
        }
        return null;
    }

    public void Release(Clutter c, string owner) => reservations.Release(KeyOf(c.Pos), owner);

    /// <summary>Where to walk to clear this: leaves hang in the air, so the ground below them.</summary>
    public BlockCoord StandNear(Clutter c)
    {
        if (c.Kind == ClutterKind.Bush) return new BlockCoord(c.Pos.X, c.Pos.Y, c.Pos.Z);
        int ground = api.World.BlockAccessor.GetTerrainMapheightAt(c.Pos) + 1;
        return new BlockCoord(c.Pos.X, ground, c.Pos.Z);
    }
}
