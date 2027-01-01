using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// A better tool in store changes places with the lesser one someone carries (decision 611). Nobody walks for it: like other goods
/// from far off, it is passed across. A stone tool that metal has replaced is thrown out (decision 636).
/// </summary>
public static class ToolUpgrade
{
    /// <summary>How good a tool's metal is; 0 for stone and anything else.</summary>
    public static int Rank(ItemStack? s) => System.Math.Max(0, Grade(s));

    private static int Grade(ItemStack? s) => s?.Collectible?.Code?.Path is { } path ? ToolGrade.Of(path) : -1;

    private static bool MetalOf(ItemStack? s, EnumTool tool) => s?.Collectible?.Tool == tool && Grade(s) > 0;

    public static void Run(IWorldAccessor world, TownData town)
    {
        foreach (var npc in town.Npcs)
        {
            if (!((IServerWorldAccessor)world).LoadedEntities.TryGetValue(npc.EntityId, out var e) || e is not EntityTownsperson { Alive: true, Carry: { } bag } who) continue;
            var slots = bag.Where(s => !s.Empty).ToList();
            if (who.RightHandItemSlot is { Empty: false } hand) slots.Insert(0, hand);
            bool changed = false;
            foreach (var slot in slots)
            {
                if (slot.Empty || slot.Itemstack!.Collectible.Tool is not { } tool) continue;
                int has = Grade(slot.Itemstack);
                if (has < 0) continue;
                // One of stone, with one of metal already on the same person
                if (has == 0 && slots.Any(o => o != slot && MetalOf(o.Itemstack, tool)))
                {
                    var spent = slot.TakeOutWhole();
                    slot.MarkDirty();
                    changed = true;
                    world.Logger.Notification("[VintageTowns] {0} threw out a {1}, having one of metal", npc.Name, spent.Collectible.Code.Path);
                    continue;
                }
                bool Better(ItemStack s) => s.Collectible.Tool == tool && Grade(s) > has;
                var found = TownStorage.FindNearest(world, town, who.Pos.XYZ, s => Better(s));
                if (found == null || TownStorage.Inventory(world, found.Value.storage)?.Where(s => s.Itemstack != null && Better(s.Itemstack))
                        .OrderByDescending(s => Grade(s.Itemstack)).FirstOrDefault() is not { } shelf) continue;
                var old = slot.TakeOutWhole();
                slot.Itemstack = shelf.TakeOutWhole();
                if (has > 0) shelf.Itemstack = old;   // a stone one is done with
                slot.MarkDirty();
                shelf.MarkDirty();
                changed = true;
                world.Logger.Notification("[VintageTowns] {0} took up a {1} in place of a {2}", npc.Name, slot.Itemstack!.Collectible.Code.Path, old.Collectible.Code.Path);
            }
            if (changed) who.SaveCarry();
        }
        ThrowOutSpares(world, town);
    }

    /// <summary>Stone tools lying in store are thrown out while one of metal of the same kind lies there to be taken instead.</summary>
    private static void ThrowOutSpares(IWorldAccessor world, TownData town)
    {
        var stored = town.Holdings.Select(at => TownStorage.Inventory(world, at)).Where(i => i != null).SelectMany(i => i!).Where(s => s.Itemstack?.Collectible.Tool != null).ToList();
        var metal = stored.Where(s => Grade(s.Itemstack) > 0).Select(s => s.Itemstack!.Collectible.Tool!.Value).ToHashSet();
        foreach (var slot in stored.Where(s => Grade(s.Itemstack) == 0 && metal.Contains(s.Itemstack!.Collectible.Tool!.Value)))
        {
            var spent = slot.TakeOutWhole();
            slot.MarkDirty();
            world.Logger.Notification("[VintageTowns] {0}: threw out a {1}, having one of metal in store", town.Name, spent.Collectible.Code.Path);
        }
    }
}
