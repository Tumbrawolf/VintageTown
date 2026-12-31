using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// A better tool in store changes places with the lesser one someone carries (decision 611). Nobody walks for it: like other goods
/// from far off, it is passed across.
/// </summary>
public static class ToolUpgrade
{
    /// <summary>0 for stone and the rest, 1 copper, 2 any bronze.</summary>
    public static int Rank(ItemStack? s) => s?.Collectible?.Code?.Path is not { } path ? 0
        : Metals.Bronzes.Any(m => path.EndsWith("-" + m)) ? 2 : path.EndsWith("-copper") ? 1 : 0;

    public static void Run(IWorldAccessor world, TownData town)
    {
        foreach (var npc in town.Npcs)
        {
            if (!((IServerWorldAccessor)world).LoadedEntities.TryGetValue(npc.EntityId, out var e) || e is not EntityTownsperson { Alive: true, Carry: { } bag } who) continue;
            var slots = bag.Where(s => !s.Empty).ToList();
            if (who.RightHandItemSlot is { Empty: false } hand) slots.Insert(0, hand);
            foreach (var slot in slots)
            {
                if (slot.Itemstack!.Collectible.Tool is not { } tool || Rank(slot.Itemstack) >= 2) continue;
                bool Better(ItemStack s) => s.Collectible.Tool == tool && Rank(s) == 2;
                if (TownStorage.FindNearest(world, town, who.Pos.XYZ, s => Better(s)) is not { } found
                    || TownStorage.Inventory(world, found.storage)?.FirstOrDefault(s => s.Itemstack != null && Better(s.Itemstack)) is not { } shelf) continue;
                var old = slot.TakeOutWhole();
                slot.Itemstack = shelf.TakeOutWhole();
                shelf.Itemstack = old;
                slot.MarkDirty();
                shelf.MarkDirty();
                who.SaveCarry();
                world.Logger.Notification("[VintageTowns] {0} took up a {1} in place of a {2}", npc.Name, slot.Itemstack!.Collectible.Code.Path, old.Collectible.Code.Path);
            }
        }
    }
}
