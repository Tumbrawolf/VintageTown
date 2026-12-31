using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;

namespace VintageTowns.Integration;

/// <summary>
/// The town's tanning barrels (decision 603). They are the game's own, so the soaking and steeping run by the game's clock with
/// nobody near. The town puts in and takes out what a player would by hand.
/// </summary>
public static class TanningWork
{
    private static BlockPos At(BlockCoord c) => new(c.X, c.Y, c.Z);
    private static string Path(ItemStack? s) => s?.Collectible?.Code?.Path ?? "";

    private static BlockEntityBarrel? Entity(IWorldAccessor world, BlockCoord at) => world.BlockAccessor.GetBlockEntity(At(at)) as BlockEntityBarrel;

    /// <summary>Forgets barrels that have been broken or taken.</summary>
    public static void Sync(IWorldAccessor world, TownData town)
    {
        foreach (var (use, spot) in town.Barrels.ToList())
            if (world.BlockAccessor.GetChunkAtBlockPos(At(spot.At)) != null && Entity(world, spot.At) == null) town.Barrels.Remove(use);
    }

    private static string Liquid(ItemStack? s) => Path(s) switch
    {
        "" => "", "waterportion" => "water", "limewaterportion" => "limewater", "dilutedboraxportion" => "borax",
        "weaktanninportion" => "weaktannin", "strongtanninportion" => "strongtannin", _ => "other",
    };

    private static int PerLitre(ItemStack? s) => s == null ? 100 : (int)(BlockLiquidContainerBase.GetContainableProps(s)?.ItemsPerLitre ?? 100);

    public static Dictionary<int, Tanning.Barrel> Read(IWorldAccessor world, TownData town)
    {
        var read = new Dictionary<int, Tanning.Barrel>();
        foreach (var (use, spot) in town.Barrels)
            if (Entity(world, spot.At) is { } barrel)
            {
                var liquid = barrel.Inventory[1].Itemstack;
                read[use] = new Tanning.Barrel(Liquid(liquid), liquid == null ? 0 : liquid.StackSize / PerLitre(liquid), Path(barrel.Inventory[0].Itemstack), barrel.Sealed);
            }
        return read;
    }

    /// <summary>What the town holds, with what one person carries, by item.</summary>
    public static Dictionary<string, int> Stock(IWorldAccessor world, TownData town, IInventory bag)
    {
        var stock = new Dictionary<string, int>();
        var slots = town.Holdings.SelectMany(at => (IEnumerable<ItemSlot>?)TownStorage.Inventory(world, at) ?? Array.Empty<ItemSlot>()).Concat(bag);
        foreach (var slot in slots)
            if (!slot.Empty) stock[Path(slot.Itemstack)] = stock.GetValueOrDefault(Path(slot.Itemstack)) + slot.StackSize;
        return stock;
    }

    /// <summary>Three barrels are wanted once there are hides to tan and a tailor to tan them.</summary>
    public static void EnsureOrder(IWorldAccessor world, TownData town, CraftOrders orders)
    {
        if (town.Npcs.All(n => n.Job != Jobs.Tailor) || orders.For(town).Any(o => o.RecipeId == "barrel")) return;
        if (HunterWork.Stored(world, town, s => Path(s).StartsWith("hide-raw-")) == 0) return;
        if (town.Barrels.Count + HunterWork.Stored(world, town, s => Path(s) == "barrel") < Tanning.Barrels) orders.Add(town, "barrel", 1);
    }

    /// <summary>Stands the barrel in the bag somewhere open near home, for the first use that has none.</summary>
    public static bool Place(IWorldAccessor world, TownData town, IInventory bag, BlockCoord standing)
    {
        var slot = bag.FirstOrDefault(s => Path(s.Itemstack) == "barrel");
        int use = Enumerable.Range(0, Tanning.Barrels).FirstOrDefault(u => !town.Barrels.ContainsKey(u), -1);
        if (use < 0 || slot?.Itemstack?.Block is not { } block || (CraftHouse.BarrelSpot(world, town) ?? ChestMaker.Spot(world, town, indoors: false)) is not { } spot
            || spot.X == standing.X && spot.Z == standing.Z) return false;   // never round someone's own legs
        world.BlockAccessor.SetBlock(block.BlockId, At(spot));
        if (Entity(world, spot) == null) { world.BlockAccessor.SetBlock(0, At(spot)); return false; }
        slot.TakeOut(1);
        slot.MarkDirty();
        town.Barrels[use] = new BarrelSpot { At = spot };
        return true;
    }

    private static int Held(IInventory bag, string path) => bag.Where(s => Path(s.Itemstack) == path).Sum(s => s.StackSize);

    private static ItemStack? Take(IInventory bag, string path, int many)
    {
        ItemStack? taken = null;
        foreach (var slot in bag)
        {
            if (many <= 0 || Path(slot.Itemstack) != path) continue;
            var some = slot.TakeOut(Math.Min(many, slot.StackSize));
            many -= some.StackSize;
            if (taken == null) taken = some; else taken.StackSize += some.StackSize;
            slot.MarkDirty();
        }
        return taken;
    }

    /// <summary>Grinds what is in the bag for the soaking, as turning the quern would.</summary>
    public static string Grind(IWorldAccessor world, Tanning.Job job, IInventory bag, Vec3d feet)
    {
        int many = Math.Min(job.ReagentCount, Held(bag, job.Reagent));
        if (Tanning.Ground(job.Reagent) is not { } made || many == 0 || world.GetItem(new AssetLocation("game:" + made.product)) is not { } product) return "had nothing to grind";
        Take(bag, job.Reagent, many);
        TownStorage.GiveOrDrop(world, bag, new ItemStack(product, many * made.per), feet);
        return $"ground {many * made.per} {made.product} for the tanning";
    }

    /// <summary>Does at its barrel what the job says, from what is in the bag. Water has been fetched by then.</summary>
    public static string Do(IWorldAccessor world, TownData town, Tanning.Job job, IInventory bag, Vec3d feet)
    {
        if (!town.Barrels.TryGetValue(job.Barrel, out var stands) || Entity(world, stands.At) is not { Sealed: false } barrel) return "found the barrel gone or sealed";
        ItemSlot solid = barrel.Inventory[0], liquid = barrel.Inventory[1];
        if (job.Kind == Tanning.Kind.Empty) { liquid.Itemstack = null; liquid.MarkDirty(); return "emptied a barrel"; }
        if (job.Kind == Tanning.Kind.TakeOut)
        {
            if (solid.Itemstack is not { } made) return "found the barrel empty";
            solid.Itemstack = null;
            solid.MarkDirty();
            string what = $"{made.StackSize} {Path(made)}";   // handing it over empties the stack
            TownStorage.GiveOrDrop(world, bag, made, feet);
            return $"took {what} from the barrel";
        }
        if (job.ReagentCount > 0 && Held(bag, job.Reagent) < job.ReagentCount || job.SolidCount > 0 && Held(bag, job.Solid) < job.SolidCount)
            return "had not all the barrel needed";
        if (job.Litres > 0)
        {
            string code = job.Liquid switch { "water" => "waterportion", "limewater" => "limewaterportion", _ => "dilutedboraxportion" };
            if (world.GetItem(new AssetLocation("game:" + code)) is not { } item) return "could not tell what to pour";
            if (job.ReagentCount > 0) Take(bag, job.Reagent, job.ReagentCount);
            var pour = new ItemStack(item);
            int before = liquid.Itemstack?.Collectible == item ? liquid.Itemstack!.StackSize : 0;
            pour.StackSize = before + job.Litres * PerLitre(pour);
            liquid.Itemstack = pour;
            liquid.MarkDirty();
        }
        if (job.SolidCount > 0)
        {
            solid.Itemstack = Take(bag, job.Solid, job.SolidCount);
            solid.MarkDirty();
        }
        if (!job.Seal) return $"filled a barrel with {job.Litres} litres of {job.Liquid}";
        string put = Path(solid.Itemstack);
        // Sealed with nothing to make of it, the game only unseals it again: give it back and say so
        if (barrel.CurrentRecipe is not { SealHours: > 0 } recipe)
        {
            if (solid.Itemstack is { } back) { solid.Itemstack = null; solid.MarkDirty(); TownStorage.GiveOrDrop(world, bag, back, feet); }
            world.Logger.Warning("[VintageTowns] The barrel at {0} would make nothing of {1} {2}", stands.At, job.SolidCount, put);
            return "found the barrel would make nothing of it";
        }
        barrel.SealBarrel();
        return $"sealed {put} in a barrel for {recipe.SealHours:0} hours";
    }
}
