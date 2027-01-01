using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>Where people keep falling two blocks or more, the town hangs a ladder from its stores (decision 649).</summary>
public static class LedgeWork
{
    public static void Fell(ICoreServerAPI api, VintageTownsModSystem mod, EntityAgent entity, BlockCoord top, BlockCoord foot)
    {
        if (entity is not EntityTownsperson tp || tp.TownId == "" || mod.Towns.FindNpc(tp.TownId, tp.NpcId) is not { } m) return;
        var town = m.town;
        int drop = top.Y - foot.Y;
        if (drop < Ledges.Drop || mod.Digging is not { } digging) return;
        string key = Ledges.Key(top, foot);
        if (!Ledges.Count(town.Falls, key)) return;

        if (TownStorage.FindNearest(api.World, town, entity.Pos.XYZ, s => DigFinder.IsLadder(s)) is not { } stored
            || Stocked(api.World, town) < drop)
        {
            mod.CraftOrders?.Want(town, "ladder", drop);   // tried again at the next fall
            return;
        }
        var held = new InventoryGeneric(4, "vintagetownsledge-" + town.Id, api);
        var ba = api.World.BlockAccessor;
        foreach (int side in Ledges.Sides(foot, top))
        {
            int hung = 0, need = 0;
            for (int y = foot.Y; y < top.Y; y++)
            {
                var p = new BlockPos(foot.X, y, foot.Z);
                if (DigFinder.IsLadderBlock(ba.GetBlock(p))) continue;
                need++;
                var slot = held.FirstOrDefault(s => !s.Empty);
                if (slot == null)
                {
                    if (TownStorage.Take(api.World, stored.storage, held, s => DigFinder.IsLadder(s), drop) == 0) break;
                    slot = held.First(s => !s.Empty);
                }
                if (!digging.PlaceLadder(p, side, slot.Itemstack!)) break;
                slot.TakeOut(1);
                hung++;
            }
            if (hung < need && hung == 0) continue;   // nothing to hang one on that side
            break;
        }
        // Any not used go back
        foreach (var slot in held.Where(s => !s.Empty))
            TownStorage.GiveOrDrop(api.World, TownStorage.Inventory(api.World, stored.storage)!, slot.TakeOutWhole(), entity.Pos.XYZ);
        Ledges.Done(town.Falls, key);
        bool up = Enumerable.Range(foot.Y, drop).All(y => DigFinder.IsLadderBlock(ba.GetBlock(new BlockPos(foot.X, y, foot.Z))));
        string news = up ? $"People kept falling at {foot}, so a ladder was put up there."
            : $"People keep falling at {foot}, and no ladder could be hung there.";
        TownRegistry.Record(town, api.World.Calendar.TotalDays, news);
        api.Logger.Notification("[VintageTowns] {0}: {1}", town.Name, news);
    }

    private static int Stocked(IWorldAccessor world, TownData town) => town.Holdings
        .Sum(at => TownStorage.Inventory(world, at)?.Where(s => DigFinder.IsLadder(s.Itemstack)).Sum(s => s.StackSize) ?? 0);
}
