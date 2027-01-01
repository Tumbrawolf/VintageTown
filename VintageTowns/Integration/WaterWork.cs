using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// Townspeople moving water (decision 433): with a wooden bucket filled at a natural source, a block of ground is dug out and a
/// new source poured into it. Farm areas get watering holes of their own accord; anywhere else is a spot a player picks.
/// </summary>
public static class WaterWork
{
    private const int SourceRadius = 64;
    private static readonly Dictionary<string, (long atMs, BlockPos? source)> sources = new();

    public static bool IsBucket(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("woodbucket");

    /// <summary>Jugs hold 3 litres each, so four make up the bucketful a source takes (decision 433).</summary>
    public const int JugsForASource = 4;

    public static bool IsJug(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("jug-") && c.Path.EndsWith("-fired");

    public static bool IsVessel(ItemStack? s) => IsBucket(s) || IsJug(s);

    public static int Jugs(IEnumerable<ItemSlot> slots) => slots.Sum(s => IsJug(s.Itemstack) ? s.StackSize : 0);

    /// <summary>Whether these hold enough to carry a source: a bucket, or four jugs. Townspeople only; players still need a bucket.</summary>
    public static bool Enough(IEnumerable<ItemSlot> slots) => slots.Any(s => IsBucket(s.Itemstack)) || Jugs(slots) >= JugsForASource;

    private static bool IsWater(IBlockAccessor ba, BlockPos p) => ba.GetBlock(p, BlockLayersAccess.Fluid) is { Id: not 0, LiquidCode: "water" };

    private static BlockPos At(BlockCoord c) => new(c.X, c.Y, c.Z);

    /// <summary>Whether water poured here would stay: ground (or water) below and on all four sides, nothing solid above.</summary>
    public static bool Holds(IBlockAccessor ba, BlockPos p)
    {
        bool Wall(BlockPos n)
        {
            if (IsWater(ba, n)) return true;
            var b = ba.GetBlock(n);
            return b.Id != 0 && b.Replaceable < 5000 && b.CollisionBoxes is { Length: > 0 };
        }
        if (!Wall(p.DownCopy()) || BlockFacing.HORIZONTALS.Any(f => !Wall(p.AddCopy(f)))) return false;
        var above = ba.GetBlock(p.UpCopy());
        return above.Id == 0 || above.Replaceable >= 5000 && above is not BlockCrop;
    }

    /// <summary>Whether a block can be turned into water: loose ground that will hold it, with no crop growing on it.</summary>
    public static bool CanPour(IBlockAccessor ba, BlockPos p)
    {
        var b = ba.GetBlock(p);
        if (b is BlockFarmland) { if (ba.GetBlockEntity(p) is BlockEntityFarmland f && f.GetCrop() != null) return false; }
        else if (b.Id != 0 && !FieldPlanner.IsDiggable(b)) return false;
        return !IsWater(ba, p) && Holds(ba, p);
    }

    private static bool Watered(IBlockAccessor ba, int x, int y, int z)
    {
        var p = new BlockPos(0, 0, 0);
        for (int dx = -Irrigation.Reach; dx <= Irrigation.Reach; dx++)
            for (int dz = -Irrigation.Reach; dz <= Irrigation.Reach; dz++)
                for (int dy = -1; dy <= 0; dy++)
                {
                    p.Set(x + dx, y + dy, z + dz);
                    if (IsWater(ba, p)) return true;
                }
        return false;
    }

    /// <summary>The places in the town's farm areas that want a watering hole, wet or not.</summary>
    public static IEnumerable<BlockCoord> FarmHoles(TownData town) =>
        WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas.SelectMany(a =>
            Irrigation.Holes(a.MinX, a.MinZ, a.Width, a.Depth).Select(h => new BlockCoord(h.x, FieldPlanner.SurfaceY(a), h.z)));

    /// <summary>The next block to fill with water: the player's picks first, then dry parts of fields. Null when there is none.</summary>
    public static BlockCoord? Next(IBlockAccessor ba, TownData town)
    {
        foreach (var c in town.WaterSpots.ToList())
        {
            if (ba.GetChunkAtBlockPos(At(c)) == null) continue;
            if (IsWater(ba, At(c))) town.WaterSpots.Remove(c);
            else if (CanPour(ba, At(c))) return c;
        }
        foreach (var c in FarmHoles(town))
            if (ba.GetChunkAtBlockPos(At(c)) != null && !Watered(ba, c.X, c.Y, c.Z) && CanPour(ba, At(c))) return c;
        foreach (var c in WaterBasins.Dry(ba, town))
            if (CanPour(ba, At(c))) return c;
        return null;
    }

    /// <summary>Whether the town's goods, with what one person already carries, make up a bucket or four jugs.</summary>
    public static bool HasVessels(IWorldAccessor world, TownData town, IEnumerable<ItemSlot>? carried = null)
    {
        var slots = (carried ?? Enumerable.Empty<ItemSlot>()).ToList();
        foreach (var storage in town.Holdings)
            if (TownStorage.Inventory(world, storage) is { } inv) slots.AddRange(inv);
        return Enough(slots);
    }

    /// <summary>A natural water source to fill from, within reach of the town; looked for again every few minutes.</summary>
    public static BlockPos? Source(IWorldAccessor world, TownData town)
    {
        // The well in the square comes first (decision 638): the place to stand by it
        if (WellWork.Stand(world, (world.Api as Vintagestory.API.Server.ICoreServerAPI)?.ModLoader.GetModSystem<VintageTownsModSystem>(), town) is { } well) return well;
        long now = world.ElapsedMilliseconds;
        if (sources.TryGetValue(town.Id, out var c) && now - c.atMs < 5 * 60_000) return c.source;
        var at = town.Center;
        BlockPos? best = null;
        double bestDist = double.MaxValue;
        world.BlockAccessor.WalkBlocks(new BlockPos(at.X - SourceRadius, Math.Max(1, at.Y - 10), at.Z - SourceRadius), new BlockPos(at.X + SourceRadius, at.Y + 6, at.Z + SourceRadius),
            (block, x, y, z) =>
            {
                if (block.Code?.Path != "water-still-7") return;
                double d = (x - at.X) * (double)(x - at.X) + (z - at.Z) * (double)(z - at.Z);
                if (d < bestDist) { bestDist = d; best = new BlockPos(x, y, z); }
            });
        sources[town.Id] = (now, best);
        return best;
    }

    /// <summary>Digs out the block and pours a source into it. The soil is lost to the water.</summary>
    public static bool Pour(IWorldAccessor world, BlockPos p)
    {
        var ba = world.BlockAccessor;
        if (!CanPour(ba, p) || world.GetBlock(new AssetLocation("game:water-still-7")) is not { } water) return false;
        if (ba.GetBlock(p.UpCopy()).Id != 0) ba.SetBlock(0, p.UpCopy());
        ba.SetBlock(0, p);
        ba.SetBlock(water.BlockId, p, BlockLayersAccess.Fluid);
        ba.TriggerNeighbourBlockUpdate(p);
        world.PlaySoundAt(new AssetLocation("sounds/environment/smallsplash"), p.X + 0.5, p.Y + 0.5, p.Z + 0.5);
        return true;
    }

    /// <summary>The command: a player picks the ground they are looking at to be filled with water, or clears the picks.</summary>
    public static string Pick(IBlockAccessor ba, TownData town, BlockPos? looking, bool clear)
    {
        if (clear) { town.WaterSpots.Clear(); return $"{town.Name} has no water spots now."; }
        if (looking == null) return "Look at the block of ground you want turned into water, then choose this.";
        var at = new BlockCoord(looking.X, looking.Y, looking.Z);
        if (town.WaterSpots.Contains(at)) return $"That block is already to be filled. {town.WaterSpots.Count} waiting.";
        if (!CanPour(ba, looking)) return "Water can't go there: it needs soil, sand or gravel with solid ground or water below and on all four sides, and open above.";
        town.WaterSpots.Add(at);
        return $"A townsperson will fill that block with water ({town.WaterSpots.Count} waiting). It takes a wooden bucket or {JugsForASource} jugs in storage, and natural water within {SourceRadius} blocks.";
    }
}
