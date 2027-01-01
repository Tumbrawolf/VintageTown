using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// The potter's pit kilns (decision 521): the game's own pit kiln, loaded, lit and emptied by hand, since its own handling needs a
/// player. A kiln is one dug block with solid ground round it and nothing that burns near.
/// </summary>
public static class KilnWork
{
    private const int Clear = 3;

    public enum State { Unloaded, Uneven, Ready, Unlit, Burning, Done, Lost }

    /// <summary>The most ground is cut down to make a kiln its flat place.</summary>
    private const int MaxCut = 3;

    private static BlockPos At(BlockCoord c) => new(c.X, c.Y, c.Z);

    public static State Of(IBlockAccessor ba, BlockCoord c)
    {
        var p = At(c);
        if (ba.GetChunkAtBlockPos(p) == null) return State.Unloaded;
        var block = ba.GetBlock(p);
        if (block.Code?.Path == "pitkiln")
            return ba.GetBlockEntity(p) is BlockEntityPitKiln k ? k.Lit ? State.Burning : State.Unlit : State.Lost;
        if (ba.GetBlockEntity(p) is BlockEntityGroundStorage pots && !pots.Inventory.Empty) return State.Done;
        if (NextCut(ba, c) != null) return State.Uneven;
        return Holds(ba, p) ? State.Ready : State.Lost;
    }

    /// <summary>
    /// The next block to take away to level the ground round a kiln, highest first: soil and plants standing above its rim, in the
    /// three by three it sits in. Null when it is level.
    /// </summary>
    public static BlockPos? NextCut(IBlockAccessor ba, BlockCoord c)
    {
        for (int y = c.Y + MaxCut + 1; y > c.Y; y--)
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var p = new BlockPos(c.X + dx, y, c.Z + dz);
                    var b = ba.GetBlock(p);
                    if (b.Id != 0 && (FieldPlanner.IsDiggable(b) || b.Replaceable >= 5500) && ba.GetBlock(p, BlockLayersAccess.Fluid).Id == 0) return p;
                }
        return null;
    }

    /// <summary>Takes one block off; what comes of it goes in the bag.</summary>
    public static bool Level(IWorldAccessor world, BlockCoord c, IInventory bag, Vec3d at)
    {
        var ba = world.BlockAccessor;
        if (NextCut(ba, c) is not { } p) return false;
        var drops = ba.GetBlock(p).GetDrops(world, p, null) ?? Array.Empty<ItemStack>();
        ba.SetBlock(0, p);
        ba.TriggerNeighbourBlockUpdate(p);
        foreach (var d in drops) TownStorage.GiveOrDrop(world, bag, d, at);
        return true;
    }

    private static bool Burns(IWorldAccessor world, BlockPos p)
    {
        var b = world.BlockAccessor.GetBlock(p);
        return b.Id != 0 && b.Replaceable < 6000 && b.GetCombustibleProperties(world, null, p) is { BurnDuration: > 0 };
    }

    /// <summary>Whether a kiln can be set in this block: open above, solid and unburnable below and beside.</summary>
    private static bool Holds(IBlockAccessor ba, BlockPos p)
    {
        var here = ba.GetBlock(p);
        if (here.Id != 0 && here.Replaceable < 6000 && !FieldPlanner.IsDiggable(here)) return false;
        foreach (var at in new[] { p, p.UpCopy() })
            if (ba.GetBlock(at, BlockLayersAccess.Fluid).Id != 0) return false;
        var above = ba.GetBlock(p.UpCopy());
        if (above.Id != 0 && above.Replaceable < 6000) return false;
        if (!ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) return false;
        return BlockFacing.HORIZONTALS.All(f => ba.GetBlock(p.AddCopy(f)).SideSolid[f.Opposite.Index]);
    }

    private static BuildSiteData? Workshop(TownData town) =>
        town.Built.Append(town.Site).FirstOrDefault(b => b?.Building == Design.Workshop.Key);

    /// <summary>Somewhere inside the finished workshop for the potter to work; null before it stands.</summary>
    public static BlockCoord? Bench(VintageTownsModSystem mod, TownData town)
    {
        var b = Workshop(town);
        if (b == null || b.Level == 0 || b == town.Site && mod.SiteWork?.HasWork(town) != false) return null;
        int x = b.Area.X + b.Area.Width / 2, z = b.Area.Z + b.Area.Depth / 2;
        return mod.Walkers?.Standable(x, b.Level + 1, z) == true ? new BlockCoord(x, b.Level + 1, z) : null;
    }

    /// <summary>A place for a kiln in the town's kiln yard (decision 522), the two marked spots first; null when none will do.</summary>
    public static BlockCoord? Site(IWorldAccessor world, TownData town, System.Func<BlockPos, bool>? also = null)
    {
        if (town.Layout is not { Valid: true } data) return null;
        var ba = world.BlockAccessor;
        var yard = Districts.KilnYard(TownLayout.FromData(data));
        var spots = from x in Enumerable.Range(yard.X, yard.Width)
                    from z in Enumerable.Range(yard.Z, yard.Depth)
                    orderby Math.Min(Math.Abs(x - (yard.X + 3)), Math.Abs(x - (yard.X + 7))) + Math.Abs(z - yard.MidZ)
                    select (x, z);
        var p = new BlockPos(0, 0, 0);
        // Flat ground first, then ground that can be cut level
        foreach (var (spread, x, z) in from spread in new[] { 0, MaxCut } from s in spots select (spread, s.x, s.z))
        {
            if (town.Kilns.Any(k => Math.Abs(k.X - x) <= 3 && Math.Abs(k.Z - z) <= 3)) continue;
            // Nor on the smith's charcoal pit (decision 578)
            if (town.CharPit is { } char1 && Math.Abs(char1.X - x) <= 3 && Math.Abs(char1.Z - z) <= 3) continue;
            p.Set(x, 0, z);
            if (ba.GetChunkAtBlockPos(p) == null) continue;
            // The kiln goes as deep as the lowest ground round it, so it has a wall on every side
            int low = int.MaxValue, high = int.MinValue;
            bool soil = true;
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                {
                    int top = ba.GetRainMapHeightAt(x + i, z + j);
                    low = Math.Min(low, top);
                    high = Math.Max(high, top);
                    var b = ba.GetBlock(new BlockPos(x + i, top, z + j));
                    soil &= FieldPlanner.IsDiggable(b) && b is not BlockFarmland;
                }
            if (!soil || high - low > spread) continue;
            p.Y = low;
            if (!ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index] || !FieldPlanner.IsDiggable(ba.GetBlock(p))
                || BlockFacing.HORIZONTALS.Any(f => !ba.GetBlock(p.AddCopy(f)).SideSolid[f.Opposite.Index])) continue;
            bool safe = true;
            for (int i = -Clear; i <= Clear && safe; i++)
                for (int j = -Clear; j <= Clear && safe; j++)
                    for (int y = -1; y <= 3 && safe; y++)
                        safe = !Burns(world, new BlockPos(x + i, p.Y + y, z + j));
            if (safe && (also == null || also(p.Copy()))) return new BlockCoord(x, p.Y, z);
        }
        return null;
    }

    /// <summary>Digs the hole if need be, sets the pots and fuel from the bag into it as a finished pit kiln.</summary>
    public static bool Load(IWorldAccessor world, BlockCoord c, IInventory bag, Core.Crafting.Recipe load)
    {
        var ba = world.BlockAccessor;
        var p = At(c);
        if (Of(ba, c) != State.Ready || world.GetBlock(new AssetLocation("game:pitkiln")) is not BlockPitkiln block) return false;
        bool Has(Core.Crafting.Ingredient i) => bag.Where(s => !s.Empty && i.Matches(s.Itemstack!.Collectible.Code.ToString())).Sum(s => s.StackSize) >= i.Quantity;
        if (!load.Inputs.All(Has)) return false;

        List<ItemStack> Take(Core.Crafting.Ingredient i)
        {
            var taken = new List<ItemStack>();
            int left = i.Quantity;
            foreach (var slot in bag)
            {
                if (left <= 0) break;
                if (slot.Empty || !i.Matches(slot.Itemstack!.Collectible.Code.ToString())) continue;
                var part = slot.TakeOut(Math.Min(left, slot.StackSize));
                slot.MarkDirty();
                left -= part.StackSize;
                taken.Add(part);
            }
            return taken;
        }

        var ground = ba.GetBlock(p);
        if (ground.Id != 0)
        {
            var drops = ground.GetDrops(world, p, null);
            ba.SetBlock(0, p);
            var into = new Vec3d(p.X + 0.5, p.Y + 1, p.Z + 0.5);
            foreach (var d in drops ?? Array.Empty<ItemStack>()) world.SpawnItemEntity(d, into);
        }
        if (ba.GetBlock(p.UpCopy()).Id != 0) ba.SetBlock(0, p.UpCopy());
        ba.SetBlock(block.BlockId, p);
        if (ba.GetBlockEntity(p) is not BlockEntityPitKiln kiln) { ba.SetBlock(0, p); return false; }

        // One to a place, as a player sets them down; shingles go in by the pile
        var pots = Take(load.Inputs[0]).SelectMany(part =>
        {
            int each = part.Collectible.Code.Path.StartsWith("shingle-") ? Core.Tiles.Stack
                : part.Collectible.Code.Path.StartsWith("rawbrick-") ? Core.Brickwork.PerPlace : 1;
            return Enumerable.Range(0, (part.StackSize + each - 1) / each).Select(i =>
            {
                var one = part.Clone();
                one.StackSize = System.Math.Min(each, part.StackSize - i * each);
                return one;
            });
        }).ToList();
        for (int i = 0; i < pots.Count && i < 4; i++) kiln.Inventory[i].Itemstack = pots[i];
        int slotAt = 4;
        foreach (var fuel in load.Inputs.Skip(1))
        {
            var parts = Take(fuel);
            var stack = parts[0];
            stack.StackSize = parts.Sum(s => s.StackSize);
            kiln.Inventory[slotAt++].Itemstack = stack;
        }

        var first = kiln.Inventory[0].Itemstack!.Collectible.Code;
        var stages = block.BuildStagesByBlock.FirstOrDefault(kv => kv.Key != "*" && WildcardUtil.Match(new AssetLocation(kv.Key), first)).Value
            ?? block.BuildStagesByBlock["*"];
        var tree = new TreeAttribute();
        kiln.ToTreeAttributes(tree);
        tree.SetInt("currentBuildStage", stages.Length);
        kiln.FromTreeAttributes(tree, world);
        kiln.MarkDirty(true);
        return true;
    }

    /// <summary>Lights a loaded kiln. False when the game would not have it lit: something is wrong with the spot.</summary>
    public static bool Light(IWorldAccessor world, BlockCoord c)
    {
        if (world.BlockAccessor.GetBlockEntity(At(c)) is not BlockEntityPitKiln kiln || !kiln.CanIgnite) return false;
        kiln.TryIgnite(null);
        return true;
    }

    /// <summary>Takes what is in the hole into the bag, and takes the kiln away once nothing is left in it.</summary>
    public static int Empty(IWorldAccessor world, BlockCoord c, IInventory bag)
    {
        var ba = world.BlockAccessor;
        var p = At(c);
        if (ba.GetBlockEntity(p) is not BlockEntityContainer held) return 0;
        int moved = 0;
        foreach (var from in held.Inventory)
        {
            while (!from.Empty && bag.GetBestSuitedSlot(from, null, null)?.slot is { } into)
            {
                int n = from.TryPutInto(world, into, from.StackSize);
                if (n <= 0) break;
                into.MarkDirty();
                moved += n;
            }
        }
        if (held.Inventory.Empty) ba.SetBlock(0, p);
        else held.MarkDirty(true);
        return moved;
    }
}
