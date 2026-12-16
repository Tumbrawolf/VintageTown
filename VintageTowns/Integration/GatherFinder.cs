using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

public enum GatherKind { Berries, Reeds, Mushroom, Loose, Item }

/// <summary>Something to gather: a block at <see cref="Pos"/>, or (Item) an item entity lying there.</summary>
public record GatherTarget(GatherKind Kind, BlockPos Pos, long EntityId = 0)
{
    public override string ToString() => Kind switch
    {
        GatherKind.Berries => $"ripe berries at {Pos}",
        GatherKind.Reeds => $"reeds at {Pos}",
        GatherKind.Mushroom => $"a mushroom at {Pos}",
        GatherKind.Loose => $"loose sticks/stones at {Pos}",
        _ => $"an item lying at {Pos}",
    };
}

/// <summary>
/// Finds things to gather inside a town's gathering areas: ripe berry bushes (the bush stays),
/// reeds (cut, the root stays and regrows), mushrooms, loose sticks/stones/flint, and items
/// lying on the ground. Block positions are rescanned every 20 seconds; ripeness is checked fresh.
/// </summary>
public class GatherFinder
{
    private const long RescanAfterMs = 20_000, ReserveMs = 60_000;
    private const int Below = 8, Above = 16;

    private readonly ICoreServerAPI api;
    private readonly GameIds ids;
    private readonly Reservations reservations;
    private readonly Dictionary<string, (long atMs, List<(GatherKind kind, BlockPos pos)> spots)> cache = new();

    public GatherFinder(ICoreServerAPI api, GameIds ids, Reservations reservations)
    {
        this.api = api;
        this.ids = ids;
        this.reservations = reservations;
    }

    public static string KeyOf(GatherTarget t) => t.Kind == GatherKind.Item ? $"gather:item:{t.EntityId}" : $"gather:{t.Pos.X},{t.Pos.Y},{t.Pos.Z}";

    public void Release(GatherTarget t, string owner) => reservations.Release(KeyOf(t), owner);

    public void Invalidate(TownData town) => cache.Remove(town.Id);

    /// <summary>The harvestable part of a block (berry bushes), if any.</summary>
    public static IHarvestable? Harvestable(IBlockAccessor ba, BlockPos pos)
    {
        var be = ba.GetBlockEntity(pos);
        if (be == null) return null;
        return be as IHarvestable ?? be.Behaviors?.OfType<IHarvestable>().FirstOrDefault();
    }

    /// <summary>Whether the target is still worth going for (ripe, not yet taken).</summary>
    public bool IsStillThere(GatherTarget t, Entity gatherer, ItemSlot hand)
    {
        var ba = api.World.BlockAccessor;
        switch (t.Kind)
        {
            case GatherKind.Item:
                return api.World.GetEntityById(t.EntityId) is EntityItem { Alive: true };
            case GatherKind.Berries:
                try { return Harvestable(ba, t.Pos)?.IsHarvestable(hand, gatherer) == true; }
                catch { return false; }
            default:
                return Kind(ba.GetBlock(t.Pos)) == t.Kind;
        }
    }

    private GatherKind? Kind(Block b)
    {
        if (ids.IsBlockIn("fruitingBushes", b)) return GatherKind.Berries;
        if (ids.IsBlockIn("gatherReeds", b)) return GatherKind.Reeds;
        if (ids.IsBlockIn("gatherMushrooms", b)) return GatherKind.Mushroom;
        if (ids.IsBlockIn("gatherLoose", b)) return GatherKind.Loose;
        return null;
    }

    /// <summary>The nearest thing to gather, reserved for <paramref name="owner"/>.</summary>
    public GatherTarget? Find(TownData town, string owner, Entity gatherer, ItemSlot hand, out string reason)
    {
        var areas = WorkAreas.Pair(town.Markers, WorkAreas.Gathering).areas;
        if (areas.Count == 0)
        {
            reason = "no gathering area: mark one with two gathering markers";
            return null;
        }

        long now = api.World.ElapsedMilliseconds;
        var from = gatherer.Pos.XYZ;
        var candidates = new List<GatherTarget>();

        foreach (var (kind, pos) in Spots(town, areas))
        {
            candidates.Add(new GatherTarget(kind, pos));
        }
        foreach (var area in areas)
        {
            int low = Math.Min(area.CornerA.Y, area.CornerB.Y), high = Math.Max(area.CornerA.Y, area.CornerB.Y);
            var mid = new Vec3d((area.MinX + area.MaxX + 1) / 2.0, (low + high) / 2.0, (area.MinZ + area.MaxZ + 1) / 2.0);
            float hor = Math.Max(area.Width, area.Depth) / 2f + 1, vert = (high - low) / 2f + Above;
            foreach (var e in api.World.GetEntitiesAround(mid, hor, vert, e => e is EntityItem { Alive: true }))
            {
                var p = e.Pos.AsBlockPos;
                if (area.Contains(p.X, p.Z)) candidates.Add(new GatherTarget(GatherKind.Item, p, e.EntityId));
            }
        }

        foreach (var t in candidates.OrderBy(t => from.SquareDistanceTo(t.Pos.X + 0.5, t.Pos.Y, t.Pos.Z + 0.5)))
        {
            if (reservations.IsTakenByOther(KeyOf(t), owner, now)) continue;
            if (!IsStillThere(t, gatherer, hand)) continue;
            reservations.TryReserve(KeyOf(t), owner, now, ReserveMs);
            reason = "";
            return t;
        }
        reason = "nothing ripe or lying around in the gathering area";
        return null;
    }

    private List<(GatherKind, BlockPos)> Spots(TownData town, List<WorkArea> areas)
    {
        long now = api.World.ElapsedMilliseconds;
        if (cache.TryGetValue(town.Id, out var c) && now - c.atMs < RescanAfterMs) return c.spots;

        var ba = api.World.BlockAccessor;
        var found = new List<(GatherKind, BlockPos)>();
        foreach (var area in areas)
        {
            int low = Math.Min(area.CornerA.Y, area.CornerB.Y), high = Math.Max(area.CornerA.Y, area.CornerB.Y);
            ba.WalkBlocks(new BlockPos(area.MinX, Math.Max(1, low - Below), area.MinZ), new BlockPos(area.MaxX, high + Above, area.MaxZ),
                (block, x, y, z) =>
                {
                    var kind = Kind(block);
                    if (kind != null) found.Add((kind.Value, new BlockPos(x, y, z)));
                });
        }
        cache[town.Id] = (now, found);
        return found;
    }
}
