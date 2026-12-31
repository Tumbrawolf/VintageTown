using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Bags for townspeople (decision 413): whoever is at a chest with a better bag in it puts it on for its extra slots. Gatherers and
/// builders come first. A town with reeds to spare weaves hand baskets until everyone has something on their back.
/// </summary>
public static class BagWork
{
    private const double Reach = 4;
    /// <summary>Reed tops kept back for chests before any go into baskets.</summary>
    private const int ReedsSpare = 34;

    /// <summary>The extra slots a bag of the game gives a townsperson; 0 for anything else, or a bag with things in it.</summary>
    public static int Slots(ItemStack? s)
    {
        if (s?.Collectible?.Code is not { Domain: "game" } c) return 0;
        var p = c.Path;
        if (!(p.StartsWith("basket-normal-") || p.StartsWith("linensack") || p.StartsWith("hunterbackpack") || p.StartsWith("backpack-") || p == "miningbag"))
            return 0;
        var inside = s.Attributes.GetTreeAttribute("backpack")?.GetTreeAttribute("slots");
        if (inside != null && inside.Any(v => (v.Value.GetValue() as ItemStack) != null)) return 0;   // somebody's things are in it
        return s.ItemAttributes?["backpack"]?["quantitySlots"].AsInt() ?? 0;
    }

    private static bool Carriers(NpcData n) => n.Job is Jobs.Gatherer or Jobs.Builder;

    public static void Run(ICoreServerAPI api, TownData town)
    {
        var world = api.World;
        var people = world.LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == town.Id && e.Alive && e.Carry != null).ToList();
        if (people.Count == 0) return;
        var stores = town.Storage.Select(c => (at: c, inv: TownStorage.Inventory(world, c))).Where(s => s.inv != null).ToList();
        int spare = stores.Sum(s => s.inv!.Where(slot => Slots(slot.Itemstack) > 0).Sum(slot => slot.StackSize));
        var bare = people.Where(e => e.Bag == null).ToList();
        if (spare == 0) { Order(api, town, bare.Count); return; }
        // How many bare carriers there are: everyone else leaves that many in store for them
        int owed = bare.Count(e => town.Npcs.FirstOrDefault(n => n.Id == e.NpcId) is { } n && Carriers(n));
        foreach (var who in people.OrderByDescending(e => town.Npcs.FirstOrDefault(n => n.Id == e.NpcId) is { } n && Carriers(n)))
        {
            bool first = town.Npcs.FirstOrDefault(n => n.Id == who.NpcId) is { } npc && Carriers(npc);
            if (!first && spare <= owed) continue;
            int has = Slots(who.Bag);
            foreach (var (at, inv) in stores)
            {
                if (who.Pos.DistanceTo(new Vintagestory.API.MathTools.Vec3d(at.X + 0.5, at.Y, at.Z + 0.5)) > Reach) continue;
                var best = inv!.Where(slot => Slots(slot.Itemstack) > has).OrderByDescending(slot => Slots(slot.Itemstack)).FirstOrDefault();
                if (best == null) continue;
                var old = who.Bag;
                var taken = best.TakeOut(1);
                who.Wear(taken);
                if (old != null) TownStorage.GiveOrDrop(world, who.Carry!, old, who.Pos.XYZ);
                best.MarkDirty();
                who.SaveCarry();
                api.Logger.Notification("[VintageTowns] {0}: {1} puts on a {2} ({3} more slots)", town.Name, who.GetName(), taken.Collectible.Code.Path, Slots(taken));
                spare--;
                if (old == null && first) owed--;
                break;
            }
        }
    }

    private static void Order(ICoreServerAPI api, TownData town, int bare)
    {
        if (bare == 0 || api.ModLoader.GetModSystem<VintageTownsModSystem>().CraftOrders is not { } orders) return;
        if (orders.For(town).Any(o => o.RecipeId is "handbasket" or "handbasket-papyrus" or "linensack")) return;
        if (ChestMaker.Wanted(api.World, town)) return;   // chests and vessels come before bags
        int Held(string path) => HunterWork.Stored(api.World, town, s => s?.Collectible?.Code?.Path == path);
        if (Held("cattailtops") >= ReedsSpare) orders.Add(town, "handbasket", 1);
        else if (Held("papyrustops") >= ReedsSpare) orders.Add(town, "handbasket-papyrus", 1);
    }
}
