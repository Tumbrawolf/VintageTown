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
        if (stack == null || stack.Collectible is BlockContainer) return 0;
        var food = stack.Collectible.GetNutritionProperties(world, stack, eater);
        return food == null || food.Health < 0 ? 0 : Math.Max(0, food.Satiety);
    }

    /// <summary>All the food in one storage, as satiety.</summary>
    private static double In(IWorldAccessor world, IInventory inventory) =>
        inventory.Sum(slot => Satiety(world, slot.Itemstack, null) * (slot.Itemstack?.StackSize ?? 0));

    /// <summary>One person's meal from one storage: items until they're full or the food runs out. False if there was none.</summary>
    public static bool EatMeal(IWorldAccessor world, BlockCoord storage, NpcData npc, Entity eater, double satietyPerDay)
    {
        var inventory = TownStorage.Inventory(world, storage);
        return inventory != null && EatMeal(world, inventory, npc, eater, satietyPerDay);
    }

    /// <summary>The same from any inventory, such as the pack of someone away from town.</summary>
    public static bool EatMeal(IWorldAccessor world, IInventory inventory, NpcData npc, Entity eater, double satietyPerDay)
    {
        double now = world.Calendar.TotalHours;
        bool ate = false;
        foreach (var slot in inventory)
        {
            double each = Satiety(world, slot.Itemstack, eater);
            if (each <= 0) continue;
            while (!slot.Empty && Needs.Hunger(npc, now) > Needs.FullEnough)
            {
                slot.TakeOut(1);
                Needs.Eat(npc, each, satietyPerDay, now);
                ate = true;
            }
            slot.MarkDirty();
            if (Needs.Hunger(npc, now) <= Needs.FullEnough) break;
        }
        return ate;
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

        int people = town.Npcs.Count;
        if (people == 0) return true;
        double due = Needs.FoodEatenWhileAway(people, daysAway, stores.Sum(s => In(world, s)), config.SatietyPerDay, config.DaysOfFoodKeptWhileAway);
        double eaten = 0;
        foreach (var slot in stores.SelectMany(s => s))
        {
            double each = Satiety(world, slot.Itemstack, null);
            if (each <= 0) continue;
            int take = Math.Min(slot.StackSize, (int)((due - eaten) / each));
            if (take <= 0) continue;
            slot.TakeOut(take);
            slot.MarkDirty();
            eaten += take * each;
        }

        double now = world.Calendar.TotalHours, hunger = Needs.HungerAfterAway(eaten, people, daysAway, config.SatietyPerDay);
        foreach (var npc in town.Npcs) Needs.SetHunger(npc, Math.Min(hunger, Needs.Hunger(npc, now)), now);
        return true;
    }
}
