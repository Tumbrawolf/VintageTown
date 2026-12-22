using System.Linq;

using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>Finding things in, taking from and putting into a town's storage containers.</summary>
public static class TownStorage
{
    public static IInventory? Inventory(IWorldAccessor world, BlockCoord c) =>
        (world.BlockAccessor.GetBlockEntity(new BlockPos(c.X, c.Y, c.Z)) as IBlockEntityContainer)?.Inventory;

    /// <summary>The nearest storage slot holding a stack that matches.</summary>
    public static (BlockCoord storage, ItemSlot slot)? FindNearest(IWorldAccessor world, TownData town, Vec3d from,
        System.Func<ItemStack, bool> match)
    {
        (BlockCoord, ItemSlot)? best = null;
        double bestDist = double.MaxValue;
        foreach (var storage in town.Storage)
        {
            double d = storage.DistanceSq(from.X, from.Y, from.Z);
            if (d >= bestDist) continue;
            var inv = Inventory(world, storage);
            if (inv == null) continue;
            foreach (var slot in inv)
            {
                if (slot.Itemstack != null && match(slot.Itemstack))
                {
                    best = (storage, slot);
                    bestDist = d;
                    break;
                }
            }
        }
        return best;
    }

    /// <summary>The nearest storage with room for at least part of <paramref name="source"/>.</summary>
    public static BlockCoord? FindNearestWithRoomFor(IWorldAccessor world, TownData town, Vec3d from, ItemSlot source)
    {
        BlockCoord? best = null;
        double bestDist = double.MaxValue;
        foreach (var storage in town.Storage)
        {
            double d = storage.DistanceSq(from.X, from.Y, from.Z);
            if (d >= bestDist) continue;
            var inv = Inventory(world, storage);
            if (inv?.GetBestSuitedSlot(source, null, null)?.slot != null)
            {
                best = storage;
                bestDist = d;
            }
        }
        return best;
    }

    /// <summary>Moves as much of <paramref name="from"/> as fits into the storage. Returns the number of items moved.</summary>
    public static int Deposit(IWorldAccessor world, BlockCoord storage, IInventory from)
    {
        var inv = Inventory(world, storage);
        if (inv == null) return 0;

        int moved = 0;
        foreach (var source in from)
        {
            while (!source.Empty)
            {
                var target = inv.GetBestSuitedSlot(source, null, null)?.slot;
                if (target == null) break;
                int n = source.TryPutInto(world, target, source.StackSize);
                if (n <= 0) break;
                moved += n;
                target.MarkDirty();
            }
            source.MarkDirty();
        }
        return moved;
    }

    /// <summary>Moves as much of one slot as fits into the storage. Returns the number of items moved.</summary>
    public static int DepositSlot(IWorldAccessor world, BlockCoord storage, ItemSlot source)
    {
        var inv = Inventory(world, storage);
        if (inv == null) return 0;
        int moved = 0;
        while (!source.Empty)
        {
            var target = inv.GetBestSuitedSlot(source, null, null)?.slot;
            if (target == null) break;
            int n = source.TryPutInto(world, target, source.StackSize);
            if (n <= 0) break;
            moved += n;
            target.MarkDirty();
        }
        source.MarkDirty();
        return moved;
    }

    /// <summary>Takes up to <paramref name="max"/> matching items from one storage into the bag. Returns how many.</summary>
    public static int Take(IWorldAccessor world, BlockCoord storage, IInventory into, System.Func<ItemStack, bool> match, int max)
    {
        var inv = Inventory(world, storage);
        if (inv == null) return 0;
        int taken = 0;
        foreach (var slot in inv)
        {
            if (taken >= max) break;
            if (slot.Itemstack == null || !match(slot.Itemstack)) continue;
            while (!slot.Empty && taken < max)
            {
                var target = into.GetBestSuitedSlot(slot, null, null)?.slot;
                int n = target == null ? 0 : slot.TryPutInto(world, target, max - taken);
                if (n <= 0)
                {
                    var empty = into.FirstOrDefault(sl => sl.Empty);
                    if (empty == null) return taken;
                    n = slot.TryPutInto(world, empty, max - taken);
                    if (n <= 0) return taken;
                    target = empty;
                }
                taken += n;
                target.MarkDirty();
            }
            slot.MarkDirty();
        }
        return taken;
    }

    /// <summary>
    /// Puts a stack into an inventory as far as it goes. The best-suited slot can refuse (a stack that will not merge, because
    /// its freshness differs, say): then any empty slot is tried, so room in the bag is never left unused.
    /// </summary>
    private static void PutAll(IWorldAccessor world, IInventory into, ItemSlot source)
    {
        while (!source.Empty)
        {
            var target = into.GetBestSuitedSlot(source, null, null)?.slot;
            if (target == null || source.TryPutInto(world, target, source.StackSize) <= 0)
            {
                var empty = into.FirstOrDefault(sl => sl.Empty);
                if (empty == null || source.TryPutInto(world, empty, source.StackSize) <= 0) break;
            }
        }
    }

    /// <summary>Picks items lying around (spawned since <paramref name="since"/>) up into the bag. Returns how many.</summary>
    public static int PickUp(IWorldAccessor world, IInventory into, Vec3d center, float horRange, float vertRange, long since)
    {
        int taken = 0;
        var items = world.GetEntitiesAround(center, horRange, vertRange,
            e => e is EntityItem ei && ei.Alive && ei.itemSpawnedMilliseconds >= since);
        foreach (EntityItem item in items)
        {
            var source = new DummySlot(item.Itemstack);
            int before = source.StackSize;
            PutAll(world, into, source);
            taken += before - source.StackSize;
            if (source.Empty) item.Die(EnumDespawnReason.PickedUp);
            else item.Itemstack = source.Itemstack;
        }
        return taken;
    }

    /// <summary>Puts a stack into an inventory; whatever doesn't fit is dropped at <paramref name="dropAt"/>.</summary>
    public static void GiveOrDrop(IWorldAccessor world, IInventory into, ItemStack stack, Vec3d dropAt)
    {
        var source = new DummySlot(stack);
        PutAll(world, into, source);
        if (!source.Empty) world.SpawnItemEntity(source.Itemstack, dropAt);
    }
}
