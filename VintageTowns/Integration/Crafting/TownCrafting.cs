using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Crafting;

/// <summary>A standing order to make things (from the test menu now; from the planner's stockpiling later).</summary>
public class CraftOrder
{
    public string RecipeId = "";
    public int Remaining;
    /// <summary>Made for the building site, and kept to what it still lacks.</summary>
    public bool Site;
}

/// <summary>What the town has been told to make, kept in memory (after a restart, orders are given again).</summary>
public class CraftOrders
{
    private readonly Dictionary<string, List<CraftOrder>> byTown = new();

    public IReadOnlyList<CraftOrder> For(TownData town) => byTown.TryGetValue(town.Id, out var l) ? l : new List<CraftOrder>();

    public void Add(TownData town, string recipeId, int count)
    {
        if (!byTown.TryGetValue(town.Id, out var list)) byTown[town.Id] = list = new List<CraftOrder>();
        var existing = list.FirstOrDefault(o => o.RecipeId == recipeId);
        if (existing != null) existing.Remaining += count; else list.Add(new CraftOrder { RecipeId = recipeId, Remaining = count });
    }

    /// <summary>Sets how much the building site still wants of something; an order given some other way is left as it is.</summary>
    public void Want(TownData town, string recipeId, int count)
    {
        var order = For(town).FirstOrDefault(o => o.RecipeId == recipeId);
        if (order is { Site: false }) return;
        if (order == null)
        {
            if (count <= 0) return;
            Add(town, recipeId, count);
            For(town).First(o => o.RecipeId == recipeId).Site = true;
        }
        else if (count <= 0) Remove(town, recipeId);
        else order.Remaining = count;
    }

    // Who is on each order, and until when: an order for one thing is made by one person (decision 476)
    private readonly Dictionary<(string town, string recipe), Dictionary<string, long>> makers = new();
    private const long ClaimMs = 2 * 60_000;

    /// <summary>Whether this person may work on the order: fewer others are at it than there are still to make.</summary>
    public bool Free(TownData town, CraftOrder order, string npc, long now) =>
        !makers.TryGetValue((town.Id, order.RecipeId), out var on) || on.Count(m => m.Key != npc && m.Value > now) < order.Remaining;

    public void Claim(TownData town, string recipeId, string npc, long now)
    {
        if (!makers.TryGetValue((town.Id, recipeId), out var on)) makers[(town.Id, recipeId)] = on = new();
        on[npc] = now + ClaimMs;
    }

    public void Made(TownData town, string recipeId, string npc)
    {
        if (makers.TryGetValue((town.Id, recipeId), out var on)) on.Remove(npc);
        if (!byTown.TryGetValue(town.Id, out var list)) return;
        var o = list.FirstOrDefault(x => x.RecipeId == recipeId);
        if (o != null && --o.Remaining <= 0) list.Remove(o);
    }

    public void Remove(TownData town, string recipeId)
    {
        if (byTown.TryGetValue(town.Id, out var list)) list.RemoveAll(o => o.RecipeId == recipeId);
    }

    public void Clear(TownData town) => byTown.Remove(town.Id);
}

/// <summary>
/// Making things from the town's goods by recipe, with no mini-game (decision 385). The maker fetches what is missing from
/// storage into the bag, then works for a moment, and the product lands in the bag to be taken to storage.
/// </summary>
public static class TownCrafting
{
    public static string CodeOf(ItemStack s) => s.Collectible.Code.ToString();

    /// <summary>Everything the town holds (storage and the maker's bag) by code.</summary>
    public static Dictionary<string, int> Held(IWorldAccessor world, TownData town, EntityTownsperson tp)
    {
        var held = new Dictionary<string, int>();
        void Count(ItemStack? s) { if (s != null) held[CodeOf(s)] = held.GetValueOrDefault(CodeOf(s)) + s.StackSize; }
        foreach (var slot in tp.Carry!) Count(slot.Itemstack);
        Count(tp.RightHandItemSlot?.Itemstack);
        foreach (var storage in town.Holdings)
            if (TownStorage.Inventory(world, storage) is { } inv)
                foreach (var slot in inv) Count(slot.Itemstack);
        return held;
    }

    /// <summary>What the maker holds in the bag and hand alone.</summary>
    public static Dictionary<string, int> InBag(EntityTownsperson tp)
    {
        var held = new Dictionary<string, int>();
        void Count(ItemStack? s) { if (s != null) held[CodeOf(s)] = held.GetValueOrDefault(CodeOf(s)) + s.StackSize; }
        foreach (var slot in tp.Carry!) Count(slot.Itemstack);
        Count(tp.RightHandItemSlot?.Itemstack);
        return held;
    }

    public static bool IsTool(ItemStack? s, string tool) => tool switch
    {
        "axe" => s?.Collectible?.Tool == EnumTool.Axe,
        "knife" => s?.Collectible?.Tool == EnumTool.Knife,
        "shovel" => s?.Collectible?.Tool == EnumTool.Shovel,
        "hoe" => s?.Collectible?.Tool == EnumTool.Hoe,
        "saw" => s?.Collectible?.Tool == EnumTool.Saw,
        "pickaxe" => s?.Collectible?.Tool == EnumTool.Pickaxe,
        "hammer" => s?.Collectible?.Tool == EnumTool.Hammer,
        "spear" => s?.Collectible?.Tool == EnumTool.Spear,
        "bow" => s?.Collectible?.Tool == EnumTool.Bow,
        "weapon" => s?.Collectible?.Tool is EnumTool.Spear or EnumTool.Bow,
        "chisel" => s?.Collectible?.Tool == EnumTool.Chisel,
        "shears" => s?.Collectible?.Tool == EnumTool.Shears,
        _ => false,
    };

    private static bool HasTool(string tool, IEnumerable<ItemStack?> stacks) => stacks.Any(s => IsTool(s, tool));

    /// <summary>Whether the town holds the tool a recipe needs (or the recipe needs none).</summary>
    public static bool ToolAvailable(IWorldAccessor world, TownData town, EntityTownsperson tp, Recipe r)
    {
        if (r.Tool == null) return true;
        if (HasTool(r.Tool, tp.Carry!.Select(s => s.Itemstack).Append(tp.RightHandItemSlot?.Itemstack))) return true;
        return TownStorage.FindNearest(world, town, tp.Pos.XYZ, s => IsTool(s, r.Tool)) != null;
    }

    /// <summary>
    /// What to make now for a wanted recipe: the recipe itself if the town has all it needs, otherwise the first thing that
    /// has to be made for it (hay for a roof) and can be made now. Null when something is still missing that cannot be made yet.
    /// </summary>
    public static Recipe? Doable(IWorldAccessor world, TownData town, EntityTownsperson tp, Recipe wanted, int depth = 0)
    {
        if (depth > 3) return null;
        var missing = Recipes.Missing(wanted, Held(world, town, tp));
        bool toolOk = ToolAvailable(world, town, tp, wanted);
        if (missing.Count == 0 && toolOk) return wanted;
        // Short of the usual goods: the same thing of something else the town does have (decision 544)
        if (toolOk && missing.Count > 0)
        {
            var held = Held(world, town, tp);
            if (Recipes.OtherWays(wanted).FirstOrDefault(s => Recipes.Missing(s, held).Count == 0) is { } other) return other;
        }
        if (!toolOk && wanted.Tool != null)
        {
            var toolRecipe = Recipes.Find(wanted.Tool);
            if (toolRecipe != null && Doable(world, town, tp, toolRecipe, depth + 1) is { } t) return t;
        }
        foreach (var (need, _) in missing)
            foreach (var sub in Recipes.MadeFrom(wanted).Where(r => need.Matches(r.Code)))
                if (Doable(world, town, tp, sub, depth + 1) is { } d) return d;
        return null;
    }

    /// <summary>The storage that holds something still missing from the bag for this recipe, nearest first.</summary>
    public static BlockCoord? NextFetch(IWorldAccessor world, TownData town, EntityTownsperson tp, Recipe r)
    {
        var inBag = InBag(tp);
        foreach (var (need, _) in Recipes.Missing(r, inBag))
        {
            var found = TownStorage.FindNearest(world, town, tp.Pos.XYZ, s => need.Matches(CodeOf(s)));
            if (found != null) return found.Value.storage;
        }
        if (r.Tool != null && !HasTool(r.Tool, tp.Carry!.Select(s => s.Itemstack).Append(tp.RightHandItemSlot?.Itemstack)))
            return TownStorage.FindNearest(world, town, tp.Pos.XYZ, s => IsTool(s, r.Tool))?.storage;
        return null;
    }

    /// <summary>Whether everything for one batch is now in the bag.</summary>
    public static bool Ready(EntityTownsperson tp, Recipe r) =>
        Recipes.Missing(r, InBag(tp)).Count == 0
        && (r.Tool == null || HasTool(r.Tool, tp.Carry!.Select(s => s.Itemstack).Append(tp.RightHandItemSlot?.Itemstack)));

    /// <summary>Takes what is missing from this storage into the bag. Returns how many items moved.</summary>
    /// <summary>
    /// The goods that waiting orders are short of, as the patterns that would fill them: nothing made on the side should take these,
    /// or a few sticks at a time go into spare tools and the order that needs seven is never made (the ladder of seed 26775993).
    /// </summary>
    public static HashSet<string> Short(IWorldAccessor world, TownData town, EntityTownsperson tp, IEnumerable<Recipe> orders)
    {
        var slots = town.Holdings.Select(at => TownStorage.Inventory(world, at)).Where(i => i != null).SelectMany(i => i!)
            .Concat(tp.Carry!).Where(s => !s.Empty).ToList();
        return orders.SelectMany(r => r.Inputs)
            .Where(need => slots.Where(s => need.Matches(CodeOf(s.Itemstack!))).Sum(s => s.StackSize) < need.Quantity)
            .SelectMany(need => need.Patterns).ToHashSet();
    }

    public static int FetchInto(IWorldAccessor world, BlockCoord storage, EntityTownsperson tp, Recipe r)
    {
        int moved = 0;
        foreach (var (need, missing) in Recipes.Missing(r, InBag(tp)))
            moved += TownStorage.Take(world, storage, tp.Carry!, s => need.Matches(CodeOf(s)), missing);
        if (r.Tool != null && !HasTool(r.Tool, tp.Carry!.Select(s => s.Itemstack).Append(tp.RightHandItemSlot?.Itemstack)))
            moved += TownStorage.Take(world, storage, tp.Carry!, s => IsTool(s, r.Tool), 1);
        return moved;
    }

    public static ItemStack? MakeStack(IWorldAccessor world, Recipe r)
    {
        var loc = new AssetLocation(r.Code);
        if (r.IsItem) { var item = world.GetItem(loc); return item == null ? null : new ItemStack(item, r.Quantity); }
        var block = world.GetBlock(loc);
        if (block == null) return null;
        var stack = new ItemStack(block, r.Quantity);
        if (r.Code.StartsWith("game:lantern-"))
        {
            stack.Attributes.SetString("material", r.Type ?? "copper");
            stack.Attributes.SetString("lining", "plain");
            stack.Attributes.SetString("glass", "quartz");
        }
        else if (r.Type != null) stack.Attributes.SetString("type", r.Type);   // the game's containers keep their material here
        if (r.Code == "game:crate") stack.Attributes.SetString("lidState", "closed");
        return stack;
    }

    /// <summary>Uses up the inputs from the bag and puts the product in it. Says what happened.</summary>
    public static (bool ok, string message) Craft(IWorldAccessor world, EntityTownsperson tp, Recipe r)
    {
        if (!Ready(tp, r)) return (false, $"was missing something for {r.Name}");
        var product = MakeStack(world, r);
        if (product == null) return (false, $"could not make {r.Name}: the game has no {r.Code}");

        foreach (var ing in r.Inputs)
        {
            int need = ing.Quantity;
            foreach (var slot in tp.Carry!)
            {
                if (need <= 0) break;
                if (slot.Empty || !ing.Matches(CodeOf(slot.Itemstack))) continue;
                int take = System.Math.Min(need, slot.StackSize);
                slot.TakeOut(take);
                slot.MarkDirty();
                need -= take;
            }
            var hand = tp.RightHandItemSlot;
            if (need > 0 && hand is { Empty: false } && ing.Matches(CodeOf(hand.Itemstack)))
            {
                int take = System.Math.Min(need, hand.StackSize);
                hand.TakeOut(take);
                hand.MarkDirty();
            }
        }
        if (r.Tool != null)
        {
            // the tool is worn, not used up
            var holder = tp.Carry!.FirstOrDefault(s => IsTool(s.Itemstack, r.Tool)) ?? tp.RightHandItemSlot;
            if (holder is { Empty: false } && IsTool(holder.Itemstack, r.Tool)) { holder.Itemstack.Collectible.DamageItem(world, tp, holder, 1, true); holder.MarkDirty(); }
        }
        int count = product.StackSize;   // putting it in the bag empties the stack
        Tally.Gained(world, "made", tp.Carry!, () => TownStorage.GiveOrDrop(world, tp.Carry!, product, tp.Pos.XYZ));
        tp.SaveCarry();
        return (true, $"made {count}x {r.Name}");
    }
}
