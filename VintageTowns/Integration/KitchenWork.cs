using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// The town's cooking fire and pots (decision 556): the game's own firepit, filled, lit and emptied by hand. The firepit does the
/// cooking itself, so what comes out is the game's own meal.
/// </summary>
public static class KitchenWork
{
    public enum State { None, Unloaded, Idle, Cooking, Stalled, Done }

    private static BlockPos At(BlockCoord c) => new(c.X, c.Y, c.Z);

    private static bool Pot(ItemStack? s, string end) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("claypot-") && c.Path.EndsWith(end);
    public static bool IsPot(ItemStack? s) => Pot(s, "-fired");
    public static bool IsRawPot(ItemStack? s) => Pot(s, "-raw");
    public static bool IsMeal(ItemStack? s) => Pot(s, "-cooked") && s!.Collectible is BlockCookedContainerBase;

    private static bool Crock(ItemStack? s) => s?.Collectible is BlockCrock c && c.Code.Domain == "game" && c.Code.Path.EndsWith("-fired");

    /// <summary>A crock with a meal put up in it (decision 595).</summary>
    public static bool IsCrockMeal(IWorldAccessor world, ItemStack? s) => Crock(s) && ((BlockCrock)s!.Collectible).GetQuantityServings(world, s) > 0;

    public static bool IsEmptyCrock(IWorldAccessor world, ItemStack? s) => Crock(s) && ((BlockCrock)s!.Collectible).GetNonEmptyContents(world, s).Length == 0;

    /// <summary>A meal in a pot or a crock.</summary>
    public static bool HasMeal(IWorldAccessor world, ItemStack? s) => IsMeal(s) || IsCrockMeal(world, s);

    public static float Servings(IWorldAccessor world, ItemStack? s) =>
        HasMeal(world, s) ? ((BlockCookedContainerBase)s!.Collectible).GetQuantityServings(world, s) : 0;

    private static ItemSlot? Stored(IWorldAccessor world, TownData town, System.Func<ItemStack, bool> which) =>
        town.Storage.Select(at => TownStorage.Inventory(world, at)).Where(i => i != null).SelectMany(i => i!)
            .FirstOrDefault(s => s.Itemstack != null && which(s.Itemstack));

    /// <summary>Fills the town's empty crocks from a pot of porridge and seals each with rendered fat. How many were filled.</summary>
    public static int PutUp(IWorldAccessor world, TownData town, ItemSlot potSlot, Vec3d feet)
    {
        int filled = 0;
        while (IsMeal(potSlot.Itemstack) && Servings(world, potSlot.Itemstack) >= 1)
        {
            var stored = Stored(world, town, s => IsEmptyCrock(world, s));
            var fat = Stored(world, town, s => s.Collectible.Code.Path == "fat-rendered");
            if (stored == null || fat == null) break;
            var pot = (BlockCookedContainerBase)potSlot.Itemstack!.Collectible;
            float servings = Servings(world, potSlot.Itemstack), part = System.Math.Min(Core.Cooking.CrockServings, servings);
            var contents = pot.GetNonEmptyContents(world, potSlot.Itemstack).Select(c => c.Clone()).ToArray();
            string recipe = pot.GetRecipeCode(world, potSlot.Itemstack) ?? "porridge";
            var crock = stored.TakeOut(1);
            ((BlockCookedContainerBase)crock.Collectible).SetContents(recipe, crock, contents, part);
            crock.Attributes.SetBool("sealed", true);
            fat.TakeOut(1);
            fat.MarkDirty();
            // Back where it came from, or into the first free place when others are still stacked there
            var into = stored.Empty ? stored : town.Storage.Select(at => TownStorage.Inventory(world, at)).Where(i => i != null)
                .SelectMany(i => i!).FirstOrDefault(s => s.Empty);
            if (into == null) world.SpawnItemEntity(crock, feet);
            else
            {
                into.Itemstack = crock;
                into.MarkDirty();
            }
            stored.MarkDirty();
            if (servings - part < 0.25f) potSlot.Itemstack = EmptyPot(world, potSlot.Itemstack);
            else pot.SetQuantityServings(world, potSlot.Itemstack, servings - part);
            potSlot.MarkDirty();
            filled++;
        }
        return filled;
    }

    /// <summary>
    /// Renders fat at the fire by hand. The game's own pot leaves what it renders lying where no one collects it, so the fat
    /// and wood are spent from the bag and the rendered fat put in it. How much was rendered.
    /// </summary>
    public static int RenderFat(IWorldAccessor world, IInventory bag, Recipe render, Vec3d feet)
    {
        if (world.GetItem(new AssetLocation("game:fat-rendered")) is not { } rendered) return 0;
        if (render.Inputs.Any(i => Count(bag, i) < i.Quantity)) return 0;
        foreach (var i in render.Inputs) Take(bag, i);
        int made = render.Inputs.Last().Quantity;
        TownStorage.GiveOrDrop(world, bag, new ItemStack(rendered, made), feet);
        return made;
    }

    /// <summary>The pot a meal is left in once it is eaten up.</summary>
    public static ItemStack? EmptyPot(IWorldAccessor world, ItemStack meal)
    {
        var code = meal.Collectible.Attributes?["emptiedBlockCode"].AsString();
        var block = world.GetBlock(code != null ? new AssetLocation(code) : meal.Collectible.CodeWithVariant("type", "fired"));
        return block == null ? null : new ItemStack(block);
    }

    private static BlockEntityFirepit? Fire(IWorldAccessor world, BlockCoord c) => world.BlockAccessor.GetBlockEntity(At(c)) as BlockEntityFirepit;

    public static State Of(IWorldAccessor world, BlockCoord? at)
    {
        if (at is not { } c) return State.None;
        if (world.BlockAccessor.GetChunkAtBlockPos(At(c)) == null) return State.Unloaded;
        if (Fire(world, c) is not { } fire) return State.None;
        if (!fire.outputSlot.Empty || IsMeal(fire.inputSlot.Itemstack)) return State.Done;
        if (fire.inputSlot.Empty) return State.Idle;
        // Wood left on a fire that has been put out cooks nothing: rain leaves it so, and it wants lighting again (decision 658)
        return fire.IsBurning || !fire.fuelSlot.Empty && fire.canIgniteFuel ? State.Cooking : State.Stalled;
    }

    /// <summary>Sets a fire down by the town's chests, if it has none.</summary>
    public static bool Place(IWorldAccessor world, TownData town)
    {
        if (world.GetBlock(new AssetLocation("game:firepit-extinct")) is not { } block || (KitchenHouse.Spot(world, town) ?? ChestMaker.Spot(world, town)) is not { } spot) return false;
        world.BlockAccessor.SetBlock(block.BlockId, At(spot));
        town.Firepit = spot;
        return true;
    }

    private static int Count(IEnumerable<ItemSlot> bag, Ingredient i) =>
        bag.Where(s => !s.Empty && i.Matches(s.Itemstack!.Collectible.Code.ToString())).Sum(s => s.StackSize);

    /// <summary>Takes one ingredient out of the bag as a single stack, of one kind.</summary>
    /// <summary>Comb squeezed into the pot: a fifth of a litre of honey each, and the wax kept (decision 614).</summary>
    private static ItemStack? Squeeze(IWorldAccessor world, IInventory bag, int combs, Vec3d feet)
    {
        Take(bag, Ingredient.Of(combs, Core.Cooking.Comb));
        if (world.GetItem(new AssetLocation("game:beeswax")) is { } wax) TownStorage.GiveOrDrop(world, bag, new ItemStack(wax, combs), feet);
        if (world.GetItem(new AssetLocation("game:honeyportion")) is not { } item) return null;
        var honey = new ItemStack(item);
        honey.StackSize = (int)(combs * 0.2f * (BlockLiquidContainerBase.GetContainableProps(honey)?.ItemsPerLitre ?? 100));
        return honey;
    }

    private static ItemStack? Take(IInventory bag, Ingredient i)
    {
        ItemStack? got = null;
        int left = i.Quantity;
        foreach (var slot in bag)
        {
            if (left <= 0) break;
            if (slot.Empty || !i.Matches(slot.Itemstack!.Collectible.Code.ToString())) continue;
            if (got != null && !got.Collectible.Code.Equals(slot.Itemstack.Collectible.Code)) continue;
            var part = slot.TakeOut(System.Math.Min(left, slot.StackSize));
            slot.MarkDirty();
            left -= part.StackSize;
            if (got == null) got = part;
            else got.StackSize += part.StackSize;
        }
        return got;
    }

    /// <summary>Fills the pot over the fire from the bag and lights it. False, with the bag untouched or given back, if it would not cook.</summary>
    public static bool Load(IWorldAccessor world, BlockCoord c, IInventory bag, Recipe porridge, Vec3d feet)
    {
        if (Fire(world, c) is not { } fire || !fire.inputSlot.Empty || !fire.outputSlot.Empty) return false;
        if (porridge.Inputs.Any(i => Count(bag, i) < i.Quantity)) return false;

        var pot = porridge.Inputs[0];
        var wood = porridge.Inputs[1];
        var food = porridge.Inputs.Skip(2).Where(i => i.Patterns[0] != Core.Cooking.Jug).ToList();
        int servings = Core.Cooking.ServingsOf(porridge);
        fire.inputSlot.Itemstack = Take(bag, pot);
        fire.inputSlot.MarkDirty();

        // Each cooking slot holds one kind, one item of it to a serving
        var slots = fire.otherCookingSlots;
        int next = 0;
        if (porridge.Id == "soup" && world.GetItem(new AssetLocation("game:waterportion")) is { } water)   // a litre a serving, drawn for it
        {
            var stock = new ItemStack(water);
            stock.StackSize = (int)(servings * (BlockLiquidContainerBase.GetContainableProps(stock)?.ItemsPerLitre ?? 100));
            slots[next].Itemstack = stock;
            slots[next++].MarkDirty();
        }
        foreach (var i in food)
            for (int lots = i.Quantity / servings; lots > 0 && next < slots.Length; lots--)
            {
                slots[next].Itemstack = i.Patterns[0] == Core.Cooking.Comb ? Squeeze(world, bag, servings, feet) : Take(bag, Ingredient.Of(servings, i.Patterns));
                slots[next++].MarkDirty();
            }

        var container = fire.inputSlot.Itemstack?.Collectible as BlockCookingContainer;
        var stacks = slots.Where(s => !s.Empty).Select(s => s.Itemstack!.Clone()).ToArray();
        int made = 0;
        if (container == null || container.GetMatchingCookingRecipe(world, stacks, out made) == null || made <= 0)
        {
            world.Logger.Notification("[VintageTowns] The pot at {0} would not cook {1}; taken off again", c, porridge.Name);
            Unload(world, c, bag, feet);
            return false;
        }
        Light(world, c, bag, wood);
        return true;
    }

    private static int WoodShort(BlockEntityFirepit fire, int wanted) =>
        fire.fuelSlot.Empty ? wanted
        : fire.fuelSlot.Itemstack!.Collectible.Code.Path == "firewood" ? System.Math.Max(0, wanted - fire.fuelSlot.Itemstack.StackSize) : 0;

    /// <summary>Firewood still to be brought to see the pot on this fire through.</summary>
    public static int WoodShort(IWorldAccessor world, BlockCoord c) => Fire(world, c) is { } fire ? WoodShort(fire, Core.Cooking.WoodFor(fire.maxCookingTime())) : 0;

    /// <summary>Feeds the fire from the bag and lights it.</summary>
    public static bool Light(IWorldAccessor world, BlockCoord c, IInventory bag, Ingredient? wood = null)
    {
        if (Fire(world, c) is not { } fire) return false;
        // Wood left over from the last pot is made up to what this one takes
        var fuel = wood ?? Ingredient.Of(Core.Cooking.WoodFor(fire.maxCookingTime()), "game:firewood");
        int short_ = System.Math.Min(WoodShort(fire, fuel.Quantity), Count(bag, fuel));
        if (short_ > 0 && Take(bag, Ingredient.Of(short_, fuel.Patterns)) is { } logs)
        {
            if (fire.fuelSlot.Empty) fire.fuelSlot.Itemstack = logs;
            else fire.fuelSlot.Itemstack!.StackSize += logs.StackSize;
            fire.fuelSlot.MarkDirty();
        }
        if (fire.fuelSlot.Empty) return false;
        fire.igniteFuel();
        fire.canIgniteFuel = true;
        fire.MarkDirty(true);
        return true;
    }

    /// <summary>Takes everything off the fire into the bag: the meal when it is done, or what went in when it would not cook.</summary>
    public static int Unload(IWorldAccessor world, BlockCoord c, IInventory bag, Vec3d feet)
    {
        if (Fire(world, c) is not { } fire) return 0;
        int taken = 0;
        // The pot comes off last: taken first, the game throws what was in it on the ground
        foreach (var slot in new[] { fire.outputSlot }.Concat(fire.otherCookingSlots.ToList()).Append(fire.inputSlot))
        {
            if (slot.Empty) continue;
            var stack = slot.TakeOutWhole();
            slot.MarkDirty();
            Tally.Gained(world, "pot", bag, () => TownStorage.GiveOrDrop(world, bag, stack, feet));
            taken++;
        }
        fire.canIgniteFuel = false;
        fire.MarkDirty(true);
        return taken;
    }

    /// <summary>Stored meals that have gone off are tipped out, so the pot can be used again.</summary>
    public static void Rinse(IWorldAccessor world, TownData town)
    {
        foreach (var at in town.Storage)
            if (TownStorage.Inventory(world, at) is { } inventory)
                foreach (var slot in inventory)
                    if (HasMeal(world, slot.Itemstack) && TownFood.Satiety(world, slot.Itemstack, null) <= 0 && EmptyPot(world, slot.Itemstack!) is { } pot)
                    {
                        slot.Itemstack = pot;
                        slot.MarkDirty();
                    }
    }
}
