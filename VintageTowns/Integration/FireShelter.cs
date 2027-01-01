using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Rain puts out a fire with nothing over it, so one out of doors is given two posts and a beam across (decision 659). The posts
/// stand on two opposite sides and the other two stay open for the cook. It comes down again when the fire is moved.
/// </summary>
public static class FireShelter
{
    public static void Run(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        if (town.FireShelter is { } covered)
        {
            if (!covered.Equals(town.Firepit)) TakeDown(world, town, covered);
            return;
        }
        if (town.Firepit is not { } fire) return;
        var at = new BlockPos(fire.X, fire.Y, fire.Z);
        if (ba.GetChunkAtBlockPos(at) == null || ba.GetRainMapHeightAt(at.X, at.Z) > at.Y) return;   // not loaded, or under cover already
        foreach (bool alongX in new[] { true, false })
        {
            var (posts, beam) = ShelterPlan.Cells(alongX);
            if (!posts.Concat(beam).All(c => Free(world, at.AddCopy(c.x, c.y, c.z)))) continue;
            if (posts.Where(c => c.y == 0).Any(c => !ba.GetBlock(at.AddCopy(c.x, -1, c.z)).SideSolid[BlockFacing.UP.Index])) continue;
            if (TakeLogs(world, town) is not { } wood) return;   // tried again once the logs are in
            var post = world.GetBlock(new AssetLocation("game", "roughhewnfence-" + wood + "-empty-free"));
            var log = world.GetBlock(new AssetLocation("game", "log-placed-" + wood + (alongX ? "-we" : "-ns")))
                ?? world.GetBlock(new AssetLocation("game", "log-placed-" + wood + "-ud"));
            if (post == null || log == null) return;
            foreach (var c in posts) ba.SetBlock(post.BlockId, at.AddCopy(c.x, c.y, c.z));
            foreach (var c in beam) ba.SetBlock(log.BlockId, at.AddCopy(c.x, c.y, c.z));
            town.FireShelter = fire;
            town.FireShelterAlongX = alongX;
            world.Logger.Notification("[VintageTowns] {0}: a cover is up over the cooking fire at {1}", town.Name, fire);
            return;
        }
    }

    /// <summary>Open air with nobody standing in it.</summary>
    private static bool Free(IWorldAccessor world, BlockPos p)
    {
        if (world.BlockAccessor.GetChunkAtBlockPos(p) == null || world.BlockAccessor.GetBlock(p).Replaceable < 6000) return false;
        var mid = new Vec3d(p.X + 0.5, p.Y + 0.5, p.Z + 0.5);
        return world.GetEntitiesAround(mid, 2, 3, e => e is EntityAgent).All(e => !(System.Math.Abs(e.Pos.X - mid.X) < 0.9
            && System.Math.Abs(e.Pos.Z - mid.Z) < 0.9 && e.Pos.Y < p.Y + 1 && e.Pos.Y + e.CollisionBox.Height > p.Y));
    }

    /// <summary>Four logs of one wood out of the town's stores, and which wood that was; null while there are not enough.</summary>
    private static string? TakeLogs(IWorldAccessor world, TownData town)
    {
        var slots = town.Holdings.Select(h => TownStorage.Inventory(world, h)).Where(i => i != null).SelectMany(i => i!)
            .Where(s => s.Itemstack?.Collectible.Code is { Domain: "game" } c && c.Path.StartsWith("log-placed-"));
        var most = slots.GroupBy(s => s.Itemstack!.Collectible.Code.Path.Split('-')[2]).OrderByDescending(g => g.Sum(s => s.StackSize)).FirstOrDefault();
        if (most == null || most.Sum(s => s.StackSize) < ShelterPlan.Logs) return null;
        int left = ShelterPlan.Logs;
        foreach (var slot in most.ToList())
        {
            int n = System.Math.Min(left, slot.StackSize);
            slot.TakeOut(n);
            slot.MarkDirty();
            if ((left -= n) == 0) break;
        }
        return most.Key;
    }

    /// <summary>The fire has gone indoors: what stood over it is taken down and the logs go back.</summary>
    private static void TakeDown(IWorldAccessor world, TownData town, BlockCoord fire)
    {
        var ba = world.BlockAccessor;
        var at = new BlockPos(fire.X, fire.Y, fire.Z);
        var (posts, beam) = ShelterPlan.Cells(town.FireShelterAlongX);
        var cells = beam.Concat(posts.OrderByDescending(c => c.y)).Select(c => at.AddCopy(c.x, c.y, c.z)).ToList();
        if (cells.Any(p => ba.GetChunkAtBlockPos(p) == null)) return;
        string? wood = null;
        foreach (var p in cells)
        {
            var path = ba.GetBlock(p).Code?.Path;
            if (path == null || !path.StartsWith("roughhewnfence-") && !path.StartsWith("log-placed-")) continue;
            if (path.StartsWith("log-placed-")) wood ??= path.Split('-')[2];
            ba.SetBlock(0, p);
        }
        town.FireShelter = null;
        if (wood != null && town.Storage.Count > 0 && world.GetBlock(new AssetLocation("game", "log-placed-" + wood + "-ud")) is { } log
            && TownStorage.Inventory(world, town.Storage[0]) is { } store)
            TownStorage.GiveOrDrop(world, store, new ItemStack(log, ShelterPlan.Logs), at.ToVec3d().Add(0.5, 0.5, 0.5));
        world.Logger.Notification("[VintageTowns] {0}: the cover over the old fire place is taken down", town.Name);
    }
}
