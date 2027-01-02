using System.Collections.Generic;
using System.Linq;

using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>Finding things in, taking from and putting into a town's storage containers.</summary>
public static class TownStorage
{
    public static IInventory? Inventory(IWorldAccessor world, BlockCoord c) =>
        world.BlockAccessor.GetBlockEntity(new BlockPos(c.X, c.Y, c.Z)) switch
        {
            IBlockEntityContainer held => held.Inventory,
            BlockEntityToolrack rack => RackWork.Of(rack),
            _ => null
        };

    /// <summary>The nearest storage slot holding a stack that matches.</summary>
    /// <summary>Storage someone lately found no way to: left alone for a while, or the same walk is tried for ever.</summary>
    private static readonly System.Collections.Generic.Dictionary<BlockCoord, long> noWay = new();

    public static void CannotReach(IWorldAccessor world, BlockCoord at) => noWay[at] = world.ElapsedMilliseconds + 300_000;

    public static (BlockCoord storage, ItemSlot slot)? FindNearest(IWorldAccessor world, TownData town, Vec3d from,
        System.Func<ItemStack, bool> match)
    {
        (BlockCoord, ItemSlot)? best = null;
        double bestDist = double.MaxValue;
        foreach (var storage in town.Holdings)
        {
            double d = storage.DistanceSq(from.X, from.Y, from.Z);
            if (d >= bestDist || noWay.TryGetValue(storage, out long until) && world.ElapsedMilliseconds < until) continue;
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

    /// <summary>
    /// Whether a slot would really take some of this. Asking the game for its best-suited slot can name one that then takes nothing.
    /// </summary>
    private static bool Takes(IInventory inv, ItemSlot source) => source.Itemstack is { } goods && inv.Any(s =>
        s.Itemstack is { } there ? there.Collectible.GetMergableQuantity(there, goods, EnumMergePriority.AutoMerge) > 0 : s.CanTakeFrom(source));

    // Stores that took nothing of something, and until when to leave them be (decision 466)
    private const long RefusedMs = 10 * 60_000;
    private static readonly System.Collections.Generic.Dictionary<(BlockCoord, string), long> refused = new();

    /// <summary>Whether this store lately took none of these.</summary>
    public static bool LatelyRefused(IWorldAccessor world, BlockCoord at, ItemStack stack) =>
        refused.TryGetValue((at, stack.Collectible.Code.ToString()), out long until) && world.ElapsedMilliseconds < until;

    // Nor is anything carried to a place lately found to have no way to it: the same delivery was tried for ever
    private static bool Refused(IWorldAccessor world, BlockCoord at, ItemSlot source) =>
        noWay.TryGetValue(at, out long shut) && world.ElapsedMilliseconds < shut
        || source.Itemstack?.Collectible?.Code is { } code && refused.TryGetValue((at, code.ToString()), out long until) && world.ElapsedMilliseconds < until;

    /// <summary>A delivery moved nothing: whatever the reason, nobody is sent back there with the same goods for a while.</summary>
    private static void Refuse(IWorldAccessor world, BlockCoord at, System.Collections.Generic.List<ItemSlot> goods)
    {
        var codes = goods.Where(s => !s.Empty).Select(s => s.Itemstack!.Collectible.Code.ToString()).Distinct().ToList();
        foreach (var code in codes) refused[(at, code)] = world.ElapsedMilliseconds + RefusedMs;
        var inv = Inventory(world, at);
        world.Logger.Notification("[VintageTowns] The store at {0} ({1}, {2} of {3} slots empty) took none of {4}; looking elsewhere for a while", at,
            world.BlockAccessor.GetBlock(new BlockPos(at.X, at.Y, at.Z)).Code, inv?.Count(s => s.Empty) ?? 0, inv?.Count ?? 0, string.Join(", ", codes));
    }

    /// <summary>
    /// The last empty slots in the chests are for food (decision 560): anything else only tops up stacks of its own once they are
    /// all that is left.
    /// </summary>
    private static bool Spared(IWorldAccessor world, TownData town, ItemSlot source) =>
        source.Itemstack is { } stack && !IsFoodStuff(world, stack)
        && town.Storage.Sum(at => Inventory(world, at)?.Count(s => s.Empty) ?? 0) <= Bootstrap.SlotsForFood;

    private static bool IsFoodStuff(IWorldAccessor world, ItemStack stack) =>
        TownFood.Satiety(world, stack, null) > 0 || stack.Collectible.Code.Path is { } path && (path.StartsWith("flour-") || path.StartsWith("dough-"));

    private static bool ToppedUp(IInventory inv, ItemSlot source) => source.Itemstack is { } goods
        && inv.Any(s => s.Itemstack is { } there && there.Collectible.GetMergableQuantity(there, goods, EnumMergePriority.AutoMerge) > 0);

    /// <summary>The first of these that has somewhere to go, or else the first: what has no room must not hold back what has.</summary>
    public static ItemSlot? FirstWithPlace(IWorldAccessor world, TownData town, Vec3d from, IEnumerable<ItemSlot> slots)
    {
        var list = slots.ToList();
        return list.FirstOrDefault(s => FindNearestWithRoomFor(world, town, from, s) != null) ?? list.FirstOrDefault();
    }

    /// <summary>
    /// The best storage for a stack (decisions 386, 430): one that already holds the same thing, so goods stay together; then the one
    /// with the most empty slots, so the chests fill evenly; then the nearest. A chest with no empty slot is used only to top up stacks.
    /// </summary>
    public static BlockCoord? FindNearestWithRoomFor(IWorldAccessor world, TownData town, Vec3d from, ItemSlot source)
    {
        bool spared = Spared(world, town, source);
        // What spoils goes down to the cellar while there is room (decision 427); nothing else does
        bool keeps = town.Cellar != null && CellarWork.Keeps(world, source.Itemstack);
        if (keeps)
            foreach (var c in town.Storage.Where(c => CellarWork.Inside(town, c)).OrderBy(c => c.DistanceSq(from.X, from.Y, from.Z)))
                if (Inventory(world, c) is { } below && !Refused(world, c, source) && Takes(below, source)) return c;
        // Dug blocks go into a crate of their kind, where there is one (decision 594)
        if (source.Itemstack is { } dug && SpoilWork.CrateFor(world, town, from, dug) is { } crate && !Refused(world, crate, source)) return crate;
        // Goods with a storage area of their own go there first (decision 418); the chests take what does not fit
        if (source.Itemstack is { } goods && StorageStacks.FindRoom(world, town, from, goods) is { } stack && !Refused(world, stack, source)) return stack;
        var code = source.Itemstack?.Collectible?.Code;
        // A work building's own goods go to its chest (decision 615); that chest takes nothing else
        string house = code == null ? "" : WorkStores.BuildingFor(code.Path);
        if (house != "")
            foreach (var c in town.Storage.Where(c => HouseStores.HouseOf(town, c) == house).OrderBy(c => c.DistanceSq(from.X, from.Y, from.Z)))
                if (Inventory(world, c) is { } theirs && !Refused(world, c, source) && (spared ? ToppedUp(theirs, source) : Takes(theirs, source))) return c;
        BlockCoord? best = null;
        (int kind, int apart, int filled, double dist) bestKey = (int.MaxValue, 0, 0, double.MaxValue);
        foreach (var storage in town.Storage)
        {
            if (CellarWork.Inside(town, storage) || HouseStores.HouseOf(town, storage) != "" || Refused(world, storage, source)) continue;
            var inv = Inventory(world, storage);
            if (inv == null) continue;
            bool room = spared ? ToppedUp(inv, source) : Takes(inv, source);
            if (!room) continue;
            bool holdsSame = code != null && inv.Any(s => !s.Empty && s.Itemstack.Collectible.Code.Equals(code));
            int emptySlots = inv.Count(s => s.Empty);
            // In the shed a chest of the goods' own kind comes first (decision 417)
            var key = (kind: ShedSort.Rank(world, town, storage, inv, source.Itemstack), apart: holdsSame ? 0 : 1, filled: -emptySlots, dist: storage.DistanceSq(from.X, from.Y, from.Z));
            if (best == null || key.CompareTo(bestKey) < 0) { best = storage; bestKey = key; }
        }
        return best;
    }

    /// <summary>
    /// Puts away what belongs in this storage: each stack whose best storage is this one. If nothing belongs here, everything
    /// that fits goes in anyway, so a person is never left walking between chests with a full bag.
    /// </summary>
    public static int DepositWhereItBelongs(IWorldAccessor world, TownData town, BlockCoord here, IEnumerable<ItemSlot> slots, Vec3d from)
    {
        var list = slots.Where(s => !s.Empty).ToList();
        int moved = 0;
        var there = world.BlockAccessor.GetBlockEntity(new BlockPos(here.X, here.Y, here.Z));
        if (there is not IBlockEntityContainer || there is BlockEntityGroundStorage)   // a storage-area stack: only its own goods go on it
        {
            foreach (var slot in list) moved += StorageStacks.Put(world, town, here, slot);
            if (moved == 0 && list.Count > 0) Refuse(world, here, list);
            return moved;
        }
        if (CellarWork.Inside(town, here)) list = list.Where(s => CellarWork.Keeps(world, s.Itemstack)).ToList();
        foreach (var slot in list)
            if (FindNearestWithRoomFor(world, town, from, slot) is { } best && best.Equals(here)) moved += DepositSlot(world, here, slot);
        if (moved == 0) foreach (var slot in list.Where(s => !Spared(world, town, s))) moved += DepositSlot(world, here, slot);
        if (moved == 0 && list.Count > 0) Refuse(world, here, list);
        if (moved > 0) ChestSorter.OnDelivery(world, town, here);   // once a day (decision 430)
        return moved;
    }

    /// <summary>Moves as much of <paramref name="from"/> as fits into the storage. Returns the number of items moved.</summary>
    public static int Deposit(IWorldAccessor world, BlockCoord storage, IInventory from)
    {
        var inv = Inventory(world, storage);
        if (inv == null) return 0;

        int moved = 0;
        foreach (var source in from)
        {
            if (SpoilWork.IsCrate(storage) && !SpoilWork.CrateTakes(world, storage, source)) continue;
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
        double each = source.Itemstack is { } goods ? TownFood.Satiety(world, goods, null) : 0;
        string code = source.Itemstack?.Collectible?.Code?.Path ?? "";
        int moved = Put(world, storage, source);
        if (Tally.Stored(code, each, moved))
            world.Logger.Warning("[VintageTowns] {0} is being put into storage over and over at {1}, by: {2}", code, storage, System.Environment.StackTrace);
        return moved;
    }

    private static int Put(IWorldAccessor world, BlockCoord storage, ItemSlot source)
    {
        var inv = Inventory(world, storage);
        if (inv == null || SpoilWork.IsCrate(storage) && !SpoilWork.CrateTakes(world, storage, source)) return 0;
        int moved = 0;
        while (!source.Empty)
        {
            var target = inv.GetBestSuitedSlot(source, null, null)?.slot;
            int n = target == null ? 0 : source.TryPutInto(world, target, source.StackSize);
            if (n <= 0)
            {
                // The best-suited slot can refuse while an empty one would take it: without this a person walked to the chest again and again
                target = inv.FirstOrDefault(s => s.Empty);
                n = target == null ? 0 : source.TryPutInto(world, target, source.StackSize);
                if (n <= 0) break;
            }
            moved += n;
            target!.MarkDirty();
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
                target!.MarkDirty();
            }
            slot.MarkDirty();
        }
        var at = new BlockPos(storage.X, storage.Y, storage.Z);
        if (taken > 0 && world.BlockAccessor.GetBlockEntity(at) is BlockEntityGroundStorage pile)
        {
            if (pile.Inventory.All(s => s.Empty)) world.BlockAccessor.SetBlock(0, at);   // an emptied stack leaves no block behind
            else pile.MarkDirty(true);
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
