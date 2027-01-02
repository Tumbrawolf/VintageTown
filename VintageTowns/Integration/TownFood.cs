using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>What townspeople can eat, how much it's worth, and eating from town storage.</summary>
public static class TownFood
{
    /// <summary>
    /// How filling one item of this stack is, or 0 if townspeople won't eat it: not food, harmful
    /// (poisonous mushrooms), or in a pot, bowl or jug (eating those would use up the container).
    /// </summary>
    public static double Satiety(IWorldAccessor world, ItemStack? stack, Entity? eater)
    {
        // A cooked pot counts for all the servings in it (decision 556)
        if (KitchenWork.HasMeal(world, stack)) return Serving(world, stack!) * KitchenWork.Servings(world, stack);
        if (stack != null && IsPie(stack)) return Slice(world, stack) * Slices(stack);
        if (stack == null || stack.Collectible is BlockContainer) return 0;
        var food = stack.Collectible.GetNutritionProperties(world, stack, eater);
        return food == null || food.Health < 0 ? 0 : Math.Max(0, food.Satiety);
    }

    /// <summary>One serving from a cooked pot, by what the game says each thing in it is worth in a meal.</summary>
    private static double Serving(IWorldAccessor world, ItemStack meal) =>
        ((BlockCookedContainerBase)meal.Collectible).GetNonEmptyContents(world, meal).Sum(c =>
        {
            var food = c.ItemAttributes?["nutritionPropsWhenInMeal"].AsObject<FoodNutritionProperties>() ?? c.Collectible.GetNutritionProperties(world, c, null);
            return food == null ? 0 : Math.Max(0, food.Satiety) * Math.Max(1, c.StackSize);
        });

    /// <summary>A baked pie (decision 654): eaten a slice at a time, four to a pie.</summary>
    private static bool IsPie(ItemStack s) => s.Collectible is BlockContainer && s.Collectible.Code is { Domain: "game" } c && c.Path.StartsWith("pie-") && c.Path != "pie-raw";

    private static int Slices(ItemStack pie) => pie.Attributes.GetInt("pieSize", 4);

    private static double Slice(IWorldAccessor world, ItemStack pie) =>
        ((BlockContainer)pie.Collectible).GetNonEmptyContents(world, pie).Sum(c =>
        {
            var food = c.ItemAttributes?["nutritionPropsWhenInMeal"].AsObject<FoodNutritionProperties>() ?? c.Collectible.GetNutritionProperties(world, c, null);
            return food == null ? 0 : Math.Max(0, food.Satiety) * Math.Max(1, c.StackSize);
        }) / 4;

    /// <summary>What one mouthful of this is worth: an item, or a serving from a pot.</summary>
    private static double Portion(IWorldAccessor world, ItemStack? stack, Entity? eater) =>
        KitchenWork.HasMeal(world, stack) ? (KitchenWork.Servings(world, stack) > 0 ? Serving(world, stack!) : 0)
        : stack != null && IsPie(stack) ? Slice(world, stack) : Satiety(world, stack, eater);

    /// <summary>Takes one mouthful out of a slot; an eaten-up pot is left empty. Returns what it was worth.</summary>
    private static double Consume(IWorldAccessor world, ItemSlot slot, Entity? eater)
    {
        var stack = slot.Itemstack;
        double worth = Portion(world, stack, eater);
        if (worth <= 0) return 0;
        if (IsPie(stack!)) return Cut(slot, worth);
        if (!KitchenWork.HasMeal(world, stack)) { slot.TakeOut(1); slot.MarkDirty(); return worth; }
        float servings = KitchenWork.Servings(world, stack), left = servings - 1;
        if (left < 0.25f) slot.Itemstack = KitchenWork.EmptyPot(world, stack!);
        else ((BlockCookedContainerBase)stack!.Collectible).SetQuantityServings(world, stack, left);
        slot.MarkDirty();
        return worth * Math.Min(1, servings);
    }

    /// <summary>
    /// Takes a slice. A pie cut from a pile is set apart from the whole ones; with no room for that, the whole pie goes at once.
    /// </summary>
    private static double Cut(ItemSlot slot, double slice)
    {
        var stack = slot.Itemstack!;
        int left = Slices(stack) - 1;
        var apart = slot.StackSize > 1 ? slot.Inventory?.FirstOrDefault(s => s.Empty) : slot;
        if (left <= 0 || apart == null) { slot.TakeOut(1); slot.MarkDirty(); return slice * (left + 1); }
        if (apart != slot) { apart.Itemstack = slot.TakeOut(1); slot.MarkDirty(); }
        apart.Itemstack!.Attributes.SetInt("pieSize", left);
        apart.MarkDirty();
        return slice;
    }

    /// <summary>The things a mouthful is made of: what is in the pot, or the item itself.</summary>
    private static IEnumerable<string> Parts(IWorldAccessor world, ItemStack stack) => KitchenWork.HasMeal(world, stack) || IsPie(stack)
        ? ((BlockContainer)stack.Collectible).GetNonEmptyContents(world, stack).Select(c => c.Collectible.Code.Path).ToList()
        : new List<string> { stack.Collectible.Code.Path };

    /// <summary>All the food in one storage, as satiety.</summary>
    private static double In(IWorldAccessor world, IInventory inventory) =>
        inventory.Sum(slot => Satiety(world, slot.Itemstack, null) * (slot.Itemstack?.StackSize ?? 0));

    /// <summary>
    /// The order food is eaten in (decision 564): a cooked meal, then whatever is ready to eat, then what the town can still cook
    /// with (grain and raw meat); and in each, what will spoil soonest.
    /// </summary>
    public static (int group, double hoursLeft) Urgency(IWorldAccessor world, ItemSlot slot)
    {
        if (slot.Itemstack is not { } stack) return (3, double.MaxValue);
        var rots = stack.Collectible.UpdateAndGetTransitionStates(world, slot)?.FirstOrDefault(s => s.Props.Type == EnumTransitionType.Perish);
        double left = rots == null ? double.MaxValue : rots.FreshHoursLeft + (1 - rots.TransitionLevel) * rots.TransitionHours;
        // What is put up in crocks keeps, so it is eaten after what would spoil
        int group = KitchenWork.IsMeal(stack) ? 0 : KitchenWork.IsCrockMeal(world, stack) ? (left < Cooking.EatAnywayHours ? 1 : 2) : Cooking.KeptForCooking(stack.Collectible.Code.Path) && left >= Cooking.EatAnywayHours ? 2 : 1;
        return (group, left);
    }

    /// <summary>One person's meal from one storage: items until they're full or the food runs out. False if there was none.</summary>
    public static bool EatMeal(IWorldAccessor world, BlockCoord storage, NpcData npc, Entity eater, double satietyPerDay)
    {
        var inventory = TownStorage.Inventory(world, storage);
        return inventory != null && EatMeal(world, inventory, npc, eater, satietyPerDay);
    }

    /// <summary>The same from any inventory, such as the pack of someone away from town.</summary>
    public static bool EatMeal(IWorldAccessor world, IInventory inventory, NpcData npc, Entity eater, double satietyPerDay, System.Func<ItemStack, bool>? only = null)
    {
        double now = world.Calendar.TotalHours;
        bool ate = false;
        foreach (var slot in inventory.Where(s => !s.Empty).Select(s => (slot: s, order: Urgency(world, s))).OrderBy(x => x.order).Select(x => x.slot).ToList())
        {
            if (only != null && (slot.Itemstack == null || !only(slot.Itemstack))) continue;
            while (!slot.Empty && Portion(world, slot.Itemstack, eater) > 0 && Needs.Hunger(npc, now) > Needs.FullEnough)
            {
                // Favourites in it fill them a little more (decision 625): looked at before the food is gone
                double liked = Tastes.Bonus(Tastes.Of(npc.Id), Parts(world, slot.Itemstack!));
                double worth = Consume(world, slot, eater);
                Tally.Add("eaten", worth);
                Needs.Eat(npc, worth * liked, satietyPerDay, now);
                ate = true;
            }
            if (Needs.Hunger(npc, now) <= Needs.FullEnough) break;
        }
        return ate;
    }

    /// <summary>Takes food worth up to <paramref name="satiety"/> out of the town's stores, what spoils soonest first; returns its worth.</summary>
    public static double TakeFor(IWorldAccessor world, TownData town, double satiety)
    {
        var stores = town.Storage.Where(p => world.BlockAccessor.GetChunkAtBlockPos(p.X, p.Y, p.Z) != null)
            .Select(p => TownStorage.Inventory(world, p)).Where(i => i != null).Select(i => i!).ToList();
        double taken = 0;
        foreach (var slot in stores.SelectMany(s => s).Where(s => !s.Empty).Select(s => (slot: s, order: Urgency(world, s))).OrderBy(x => x.order).Select(x => x.slot).ToList())
            while (!slot.Empty && Portion(world, slot.Itemstack, null) is > 0 and var each && satiety - taken >= each)
                taken += Consume(world, slot, null);
        return taken;
    }

    /// <summary>
    /// Settles the time nobody was near: the town eats what it needed from its stores, down to a reserve,
    /// and everyone wakes up fed or a little hungry. Returns false if some storage isn't loaded yet.
    /// </summary>
    public static bool CatchUp(IWorldAccessor world, TownData town, double daysAway, TownsConfig config)
    {
        var stores = new List<IInventory>();
        foreach (var pos in town.Storage)
        {
            if (world.BlockAccessor.GetChunkAtBlockPos(pos.X, pos.Y, pos.Z) == null) return false;
            var inventory = TownStorage.Inventory(world, pos);
            if (inventory != null) stores.Add(inventory);
        }

        int people = town.Mouths;
        if (people == 0) return true;
        double due = Needs.FoodEatenWhileAway(people, daysAway, stores.Sum(s => In(world, s)), config.SatietyPerDay, config.DaysOfFoodKeptWhileAway);
        double eaten = 0;
        foreach (var slot in stores.SelectMany(s => s).Where(s => !s.Empty).Select(s => (slot: s, order: Urgency(world, s))).OrderBy(x => x.order).Select(x => x.slot).ToList())
            while (!slot.Empty && Portion(world, slot.Itemstack, null) is > 0 and var each && due - eaten >= each)
                eaten += Consume(world, slot, null);

        double now = world.Calendar.TotalHours, hunger = Needs.HungerAfterAway(eaten, people, daysAway, config.SatietyPerDay);
        foreach (var npc in town.Npcs) Needs.SetHunger(npc, Math.Min(hunger, Needs.Hunger(npc, now)), now);
        return true;
    }
}
