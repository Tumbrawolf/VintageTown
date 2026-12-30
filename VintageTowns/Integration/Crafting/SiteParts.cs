using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Crafting;

/// <summary>Keeps the orders for the staked building's parts up to what it still lacks (decision 576).</summary>
public static class SiteParts
{
    public static void EnsureOrders(IWorldAccessor world, TownData town, SiteWork? site, CraftOrders orders)
    {
        if (site == null || town.Site == null || !site.HasWork(town)) { Clear(town, orders); return; }
        var held = Held(world, town);
        var (walls, doors, _, _) = site.Shell(town);
        var (roof, beds) = site.Top(town);
        bool floored = site.Remaining(town).cells.Count == 0;
        var wanted = PartOrders.For(doors.Count, roof.Count(r => !r.cell.Ridge), roof.Count(r => r.cell.Ridge), beds.Count, floored ? walls.Count : 0, held);

        // With a saw, walls are made of planks rather than rammed earth
        string? sawn = null;
        if (held.Any(h => h.Key.StartsWith("saw-")))
            sawn = held.Where(h => h.Key.StartsWith("log-placed-") && h.Key.EndsWith("-ud")).OrderByDescending(h => h.Value)
                .Select(h => "planks-" + h.Key.Split('-')[2]).FirstOrDefault(id => Recipes.Find(id) != null);
        int planks = sawn == null ? 0 : (wanted["rammed"] * 6 * Core.Building.WallPlan.PlanksPerBlock + 11) / 12;
        if (sawn != null) wanted["rammed"] = 0;

        foreach (var (recipe, batches) in wanted) orders.Want(town, recipe, batches);
        foreach (var old in orders.For(town).Where(o => o.Site && o.RecipeId.StartsWith("planks-") && o.RecipeId != sawn).ToList()) orders.Remove(town, old.RecipeId);
        if (sawn != null) orders.Want(town, sawn, planks);
    }

    /// <summary>Drops the site's orders, as when nobody is crafting ahead for it.</summary>
    public static void Clear(TownData town, CraftOrders orders)
    {
        foreach (var order in orders.For(town).Where(o => o.Site).ToList()) orders.Remove(town, order.RecipeId);
    }

    /// <summary>What the town holds by code path: stored, on the building pile and in people's bags.</summary>
    private static Dictionary<string, int> Held(IWorldAccessor world, TownData town)
    {
        var held = new Dictionary<string, int>();
        void Count(IEnumerable<ItemSlot> slots)
        {
            foreach (var slot in slots)
                if (slot.Itemstack?.Collectible?.Code is { Domain: "game" } code) held[code.Path] = held.GetValueOrDefault(code.Path) + slot.StackSize;
        }
        var places = town.Holdings.ToList();
        if (town.Pile is { } pile && !places.Contains(pile.Chest)) places.Add(pile.Chest);
        foreach (var at in places)
            if (TownStorage.Inventory(world, at) is { } inv) Count(inv);
        foreach (var who in ((IServerWorldAccessor)world).LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == town.Id && e.Alive && e.Carry != null))
            Count(who.Carry!);
        return held;
    }
}
