using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>Has armour made for those who go out, and puts the best in store on them (decision 597).</summary>
public static class ArmourWork
{
    /// <summary>What is on the entity: the share of a hurt that gets through.</summary>
    public const string Attribute = "vtArmour";

    private static string Path(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c ? c.Path : "";

    private static IEnumerable<ItemSlot> Stored(IWorldAccessor world, TownData town) =>
        town.Holdings.Select(at => TownStorage.Inventory(world, at)).Where(i => i != null).SelectMany(i => i!).Where(s => !s.Empty);

    public static void Refresh(IWorldAccessor world, TownData town)
    {
        foreach (var npc in town.Npcs.Where(n => Armour.Wears(n.Job) || n.Armour.Count > 0))
        {
            if (!((IServerWorldAccessor)world).LoadedEntities.TryGetValue(npc.EntityId, out var e) || e is not EntityTownsperson who) continue;
            // Taken from the stores, so only by someone at home
            if (Armour.Wears(npc.Job) && !npc.Away && who.Pos.HorDistanceTo(new Vintagestory.API.MathTools.Vec3d(town.Center.X, town.Center.Y, town.Center.Z)) <= 64)
                foreach (var part in Armour.Parts)
                {
                    int worn = npc.Armour.Select(Armour.Of).FirstOrDefault(p => p?.part == part)?.rank ?? -1;
                    var better = Stored(world, town).Where(s => Armour.Of(Path(s.Itemstack)) is { } p && p.part == part && p.rank > worn)
                        .OrderByDescending(s => Armour.Of(Path(s.Itemstack))!.Value.rank).FirstOrDefault();
                    if (better == null) continue;
                    string path = Path(better.Itemstack);
                    better.TakeOut(1);
                    better.MarkDirty();
                    if (npc.Armour.FirstOrDefault(a => Armour.Of(a)?.part == part) is { } old)
                    {
                        npc.Armour.Remove(old);
                        if (world.GetItem(new AssetLocation("game:" + old)) is { } back && Free(world, town) is { } into)
                        {
                            into.Itemstack = new ItemStack(back);
                            into.MarkDirty();
                        }
                    }
                    npc.Armour.Add(path);
                    world.Logger.Notification("[VintageTowns] {0} put on {1}", npc.Name, path);
                }
            who.WatchedAttributes.SetFloat(Attribute, Armour.Factor(npc.Armour));
        }
    }

    private static ItemSlot? Free(IWorldAccessor world, TownData town) =>
        town.Storage.Select(at => TownStorage.Inventory(world, at)).Where(i => i != null).SelectMany(i => i!).FirstOrDefault(s => s.Empty);

    /// <summary>One piece of armour ordered at a time, and the pelts it needs.</summary>
    public static void EnsureOrder(IWorldAccessor world, TownData town, Crafting.CraftOrders orders)
    {
        var wearers = town.Npcs.Where(n => Armour.Wears(n.Job)).ToList();
        if (wearers.Count == 0 || orders.For(town).Any(o => o.RecipeId.StartsWith("lamellar-") || o.RecipeId.EndsWith("-head") || o.RecipeId.StartsWith("pelt-"))) return;
        var have = new Dictionary<string, int>();
        foreach (var slot in Stored(world, town)) have[Path(slot.Itemstack)] = have.GetValueOrDefault(Path(slot.Itemstack)) + slot.StackSize;
        int Count(string path) => have.GetValueOrDefault(path);
        int Starting(string prefix) => have.Where(h => h.Key.StartsWith(prefix)).Sum(h => h.Value);
        int Lacking(string part, int atLeast) => wearers.Count(n => !n.Armour.Any(a => Armour.Of(a) is { } p && p.part == part && p.rank >= atLeast))
            - have.Where(h => Armour.Of(h.Key) is { } p && p.part == part && p.rank >= atLeast).Sum(h => h.Value);

        // Helmets of worked metal, when the anvil has made their parts
        if (Lacking("head", 1) > 0 && Count("metalchain-copper") >= 3) { orders.Add(town, "chain-head", 1); return; }
        if (Lacking("head", 2) > 0 && Count("armor-head-chain-copper") >= 1 && Count("leather-normal-plain") >= 2)
        {
            if (Count("metalplate-copper") >= 3) { orders.Add(town, "plate-head", 1); return; }
            if (Count("metalscale-copper") >= 2) { orders.Add(town, "scale-head", 1); return; }
        }
        foreach (var (part, plates, pelts, small) in new[] { ("body", 11, 4, true), ("head", 3, 1, false), ("legs", 5, 4, true) })
        {
            if (Lacking(part, 0) <= 0 || Count("metallamellae-copper") < plates) continue;
            if ((small ? Count("hide-pelt-small") : Starting("hide-pelt-")) >= pelts) { orders.Add(town, "lamellar-" + part, 1); return; }
            // Short of pelts: oil raw hides, unless some are curing already
            if (Starting("hide-oiled-") > 0 || Count("fat-rendered") < 1) continue;
            var hides = new[] { ("small", 4), ("medium", 2), ("large", 1) }.FirstOrDefault(h => (!small || h.Item1 == "small") && Count("hide-raw-" + h.Item1) >= h.Item2);
            if (hides.Item1 != null) { orders.Add(town, "pelt-" + hides.Item1, 1); return; }
        }
    }
}
