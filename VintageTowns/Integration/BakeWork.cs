using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// The town's clay oven (decision 558): the game's own, fired, filled and emptied through the block's own methods. It is heated
/// first; the dough goes in once the fire has burned down, and bakes in what heat is left.
/// </summary>
public static class BakeWork
{
    public enum State { None, Unloaded, Cool, Heating, Hot, Baking, Ready }

    /// <summary>Heat that is still enough to start a batch in.</summary>
    private const float HotEnough = 180;

    // The block keeps these to itself, as it expects a player's hand to be doing it
    private static readonly MethodInfo? addFuel = typeof(BlockEntityOven).GetMethod("TryAddFuel", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
    private static readonly MethodInfo? putIn = typeof(BlockEntityOven).GetMethod("TryPut", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);

    private static bool Call(MethodInfo? method, BlockEntityOven oven, ItemSlot slot) => method?.Invoke(oven, new object[] { slot }) is true;

    private static BlockPos At(BlockCoord c) => new(c.X, c.Y, c.Z);
    private static BlockEntityOven? Oven(IWorldAccessor world, BlockCoord c) => world.BlockAccessor.GetBlockEntity(At(c)) as BlockEntityOven;

    public static float Heat(IWorldAccessor world, BlockCoord c) => Oven(world, c)?.ovenTemperature ?? 0;

    /// <summary>What is baking. The game shares the first place with the fuel, so it is told apart by what lies there.</summary>
    private static IEnumerable<ItemSlot> Floor(BlockEntityOven oven) =>
        oven.Inventory.Where(s => s.Itemstack?.Collectible.Code.Path is { } p && (p.StartsWith("dough-") || p.StartsWith("bread-") || p.StartsWith("pie-")));

    private static bool Done(ItemStack s) => s.Collectible.Code.Path is var p && !p.StartsWith("dough-") && !p.EndsWith("-partbaked") && p != "pie-raw";

    public static State Of(IWorldAccessor world, BlockCoord? at)
    {
        if (at is not { } c) return State.None;
        if (world.BlockAccessor.GetChunkAtBlockPos(At(c)) == null) return State.Unloaded;
        if (Oven(world, c) is not { } oven) return State.None;
        var floor = Floor(oven).ToList();
        if (oven.IsBurning || !oven.FuelSlot.Empty && floor.Count == 0) return State.Heating;
        if (floor.Count == 0) return Heat(world, c) >= HotEnough ? State.Hot : State.Cool;
        if (floor.Any(s => Done(s.Itemstack!))) return State.Ready;   // taken the moment it is done, or it chars
        return Heat(world, c) >= 100 ? State.Baking : State.Cool;
    }

    public static bool Place(IWorldAccessor world, TownData town, BlockCoord at)
    {
        if (world.GetBlock(new AssetLocation("game:clayoven-north")) is not { } block) return false;
        at = KitchenHouse.Spot(world, town) ?? at;
        world.BlockAccessor.SetBlock(block.BlockId, At(at));
        town.Oven = at;
        return true;
    }

    /// <summary>Feeds the oven firewood from the bag and lights it.</summary>
    public static bool Fire(IWorldAccessor world, BlockCoord c, IInventory bag, int logs)
    {
        if (Oven(world, c) is not { } oven) return false;
        int put = 0;
        foreach (var slot in bag)
            while (put < logs && slot.Itemstack?.Collectible.Code.Path == "firewood" && Call(addFuel, oven, slot)) put++;
        bool lit = oven.TryIgnite();
        oven.MarkDirty(true);
        return put > 0 || lit;
    }

    /// <summary>Puts the dough in the bag on the oven floor. Returns how many went in.</summary>
    public static int Fill(IWorldAccessor world, BlockCoord c, IInventory bag)
    {
        if (Oven(world, c) is not { } oven) return 0;
        int put = 0;
        foreach (var slot in bag)
            while (put < Core.Cooking.Loaves && slot.Itemstack?.Collectible.Code.Path.StartsWith("dough-") == true && Call(putIn, oven, slot)) put++;
        oven.MarkDirty(true);
        return put;
    }

    /// <summary>
    /// Makes a pie up out of the bag and puts it in (decision 654): a crust of two dough under and over four lots of two of one
    /// filling, as the game's own pies are. False, with nothing spent, if the oven would not take it.
    /// </summary>
    public static bool Pie(IWorldAccessor world, BlockCoord c, IInventory bag, string crust, string filling, Vec3d feet)
    {
        if (Oven(world, c) is not { } oven || world.GetBlock(new AssetLocation("game:pie-raw")) is not BlockContainer block) return false;
        int Have(string code) => bag.Where(s => s.Itemstack?.Collectible.Code.ToString() == code).Sum(s => s.StackSize);
        if (Have(crust) < Core.Cooking.PieDough || Have(filling) < Core.Cooking.PieFilling) return false;
        ItemStack One(string code)
        {
            ItemStack? got = null;
            int left = 2;
            foreach (var slot in bag)
            {
                if (left <= 0 || slot.Itemstack?.Collectible.Code.ToString() != code) continue;
                var part = slot.TakeOut(System.Math.Min(left, slot.StackSize));
                slot.MarkDirty();
                left -= part.StackSize;
                if (got == null) got = part; else got.StackSize += part.StackSize;
            }
            return got!;
        }
        var contents = new[] { One(crust), One(filling), One(filling), One(filling), One(filling), One(crust) };
        var pie = new ItemStack(block);
        block.SetContents(pie, contents);
        pie.Attributes.SetInt("pieSize", 4);
        pie.Attributes.SetInt("topCrustType", 1);
        pie.Attributes.SetBool("bakeable", true);
        var held = new DummySlot(pie);
        if (Call(putIn, oven, held)) { oven.MarkDirty(true); return true; }
        world.Logger.Notification("[VintageTowns] The oven at {0} would not take a pie", c);
        foreach (var stack in contents) TownStorage.GiveOrDrop(world, bag, stack, feet);
        return false;
    }

    /// <summary>Whether anything is still on the oven floor.</summary>
    public static bool Holding(IWorldAccessor world, BlockCoord c) => Oven(world, c) is { } oven && Floor(oven).Any();

    /// <summary>Takes what is on the oven floor into the bag: only what is baked, unless everything is to come out.</summary>
    public static int Empty(IWorldAccessor world, BlockCoord c, IInventory bag, Vec3d feet, bool all = false)
    {
        if (Oven(world, c) is not { } oven) return 0;
        int taken = 0;
        foreach (var slot in Floor(oven).Where(s => all || Done(s.Itemstack!)).ToList())
        {
            var stack = slot.TakeOutWhole();
            slot.MarkDirty();
            taken += stack.StackSize;
            world.Logger.Notification("[VintageTowns] Out of the oven: {0} at {1:0} degrees", stack.Collectible.Code.Path, oven.ovenTemperature);
            Tally.Gained(world, "oven", bag, () => TownStorage.GiveOrDrop(world, bag, stack, feet));
        }
        if (taken > 0) oven.MarkDirty(true);
        return taken;
    }
}
