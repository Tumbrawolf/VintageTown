using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VintageTowns.Integration;

/// <summary>
/// Stacks of goods lying on the ground at a building's pile (decision 404), using the game's own ground storage block. What may lie in
/// a stack is the game's own business: only goods that already stack on the ground (sticks, planks, thatch, shingles, firewood,
/// bricks, stone and the like, those with the "GroundStorable" behaviour) can lie here; nothing is changed in the game. Everything here reads and writes the stack directly: the game's own way in
/// (TryPutItem and TryTakeItem) assumes a player.
/// </summary>
public static class GroundStacks
{
    private static BlockEntityGroundStorage? At(IBlockAccessor ba, BlockPos pos) => ba.GetBlockEntity(pos) as BlockEntityGroundStorage;

    /// <summary>What lies in the stack at this cell and how many; null when there is none.</summary>
    public static ItemSlot? Slot(IBlockAccessor ba, BlockPos pos) => At(ba, pos) is { } be && !be.Inventory[0].Empty ? be.Inventory[0] : null;

    public static bool HasRoom(IBlockAccessor ba, BlockPos pos) => At(ba, pos) is { } be && be.Inventory[0].StackSize < be.Capacity;

    /// <summary>
    /// Lays goods on the stack at <paramref name="pos"/>, starting a new stack when the cell is empty air. Returns how many went on: 0 when
    /// the cell is taken, holds something else, is full, or the goods cannot lie on the ground.
    /// </summary>
    public static int Add(IWorldAccessor world, BlockPos pos, ItemStack goods, out string why)
    {
        why = "";
        var ba = world.BlockAccessor;
        var be = At(ba, pos);
        bool created = false;
        if (be == null)
        {
            if (ba.GetBlock(pos).Id != 0) { why = "the cell is not empty"; return 0; }
            var gs = world.GetBlock(new AssetLocation("game:groundstorage"));
            if (gs == null) { why = "no ground storage block in this game"; return 0; }
            ba.SetBlock(gs.BlockId, pos);
            be = At(ba, pos);
            created = true;
            if (be == null) { why = "the ground storage block has no entity"; return 0; }
        }

        var slot = be.Inventory[0];
        if (!slot.Empty && !slot.Itemstack.Collectible.Equals(slot.Itemstack, goods, Vintagestory.API.Config.GlobalConstants.IgnoredStackAttributes)) { why = "another kind of goods lies there"; return 0; }

        int before = slot.Empty ? 0 : slot.StackSize;
        int want = goods.StackSize;
        if (slot.Empty) slot.Itemstack = goods.Clone();
        else slot.Itemstack.StackSize += want;
        be.DetermineStorageProperties(slot);
        if (be.StorageProps == null)
        {
            slot.Itemstack = before == 0 ? null : slot.Itemstack;
            if (before > 0) slot.Itemstack!.StackSize = before;
            if (created) ba.SetBlock(0, pos);
            why = $"{goods.Collectible.Code} cannot lie in a ground stack (the game only stacks sticks, planks, thatch, shingles and the like on the ground)";
            return 0;
        }
        int room = be.Capacity - before;
        if (slot.StackSize > be.Capacity) slot.Itemstack.StackSize = be.Capacity;
        int placed = System.Math.Max(0, System.Math.Min(want, room));
        if (placed == 0 && created) ba.SetBlock(0, pos);
        else { slot.MarkDirty(); be.MarkDirty(true); }
        if (placed == 0) why = "the stack is full";
        return placed;
    }

    /// <summary>Takes up to <paramref name="count"/> from the stack; the block goes when it is empty.</summary>
    public static ItemStack? Take(IWorldAccessor world, BlockPos pos, int count)
    {
        var ba = world.BlockAccessor;
        if (At(ba, pos) is not { } be || be.Inventory[0].Empty) return null;
        var slot = be.Inventory[0];
        var taken = slot.TakeOut(System.Math.Min(count, slot.StackSize));
        slot.MarkDirty();
        if (slot.Empty) ba.SetBlock(0, pos); else be.MarkDirty(true);
        return taken;
    }
}
