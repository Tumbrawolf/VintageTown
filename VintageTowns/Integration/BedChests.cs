using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// A chest by each person's bed, where what they carry stays overnight (decision 507). It is theirs: not town storage, so
/// nothing is taken from it, sorted out of it or counted.
/// </summary>
public static class BedChests
{
    /// <summary>Whether this person has a chest with room in it to leave things in for the night.</summary>
    public static bool Usable(IWorldAccessor world, NpcData npc) =>
        npc.HasOwnChest && npc.HasBed && TownStorage.Inventory(world, npc.OwnChest) is { } inv && inv.Any(s => s.Empty);

    /// <summary>Puts what is carried into their chest; what does not fit stays in the bag.</summary>
    public static void Stash(IWorldAccessor world, NpcData npc, InventoryGeneric carry)
    {
        if (!npc.HasOwnChest || TownStorage.Inventory(world, npc.OwnChest) is not { } chest) return;
        foreach (var from in carry.Where(s => !s.Empty))
            foreach (var into in chest)
                if (!from.Empty && from.TryPutInto(world, into, from.StackSize) > 0) { into.MarkDirty(); from.MarkDirty(); }
    }

    /// <summary>Takes it all back in the morning, as far as the bag holds it.</summary>
    public static void Fetch(IWorldAccessor world, NpcData npc, InventoryGeneric carry)
    {
        if (npc.HasOwnChest && TownStorage.Inventory(world, npc.OwnChest) is { } chest && chest.Any(s => !s.Empty))
            TownStorage.Take(world, npc.OwnChest, carry, _ => true, int.MaxValue);
    }

    /// <summary>A free place against a wall beside the head of the bed, indoors and clear of doors; null when there is none.</summary>
    private static BlockCoord? Spot(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, NpcData npc)
    {
        if (!npc.HasBed || mod.Scanner is not { } scanner) return null;
        var ba = api.World.BlockAccessor;
        var bed = new BlockPos(npc.Bed.X, npc.Bed.Y, npc.Bed.Z);
        if (ba.GetChunkAtBlockPos(bed) == null) return null;
        // Not while the house is still being fitted out: the next bed may want the place
        if (town.Site is { } site && new Rect(site.Area.X, site.Area.Z, site.Area.Width, site.Area.Depth).Contains(bed.X, bed.Z)
            && mod.SiteWork?.HasWork(town) == true) return null;
        foreach (var face in BlockFacing.HORIZONTALS)
        {
            var p = bed.AddCopy(face);
            var here = ba.GetBlock(p);
            if (here.Id != 0 && here.Replaceable < 6000 || !ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) continue;
            var round = BlockFacing.HORIZONTALS.Select(f => p.AddCopy(f)).Where(n => !n.Equals(bed)).Select(n => ba.GetBlock(n)).ToList();
            if (round.Any(b => b.Code?.Path.StartsWith("door") == true) || !round.Any(b => b.SideSolid[BlockFacing.UP.Index])) continue;
            var at = new BlockCoord(p.X, p.Y, p.Z);
            if (town.Npcs.Any(n => n.HasOwnChest && n.OwnChest.Equals(at)) || scanner.Indoors(at) != true) continue;
            return at;
        }
        return null;
    }

    /// <summary>Whether someone is waiting for a chest there is room for.</summary>
    public static bool Wanted(IWorldAccessor world, TownData town) =>
        world.Api is ICoreServerAPI api && api.ModLoader.GetModSystem<VintageTownsModSystem>() is { } mod
        && town.Npcs.Any(n => !n.HasOwnChest && Spot(api, mod, town, n) != null);

    /// <summary>Sets a spare chest from storage down by a bed that has none, and moves one along when its owner changes beds.</summary>
    public static void Furnish(ICoreServerAPI api, TownData town)
    {
        if (api.ModLoader.GetModSystem<VintageTownsModSystem>() is not { } mod) return;
        var ba = api.World.BlockAccessor;
        foreach (var npc in town.Npcs)
        {
            if (!npc.HasOwnChest) continue;
            var at = new BlockPos(npc.OwnChest.X, npc.OwnChest.Y, npc.OwnChest.Z);
            if (ba.GetChunkAtBlockPos(at) == null) continue;
            if (ba.GetBlockEntity(at) is not IBlockEntityContainer) { npc.HasOwnChest = false; continue; }   // broken or taken away
            bool beside = npc.OwnChest.Y == npc.Bed.Y && System.Math.Abs(npc.OwnChest.X - npc.Bed.X) + System.Math.Abs(npc.OwnChest.Z - npc.Bed.Z) == 1;
            if (!npc.HasBed || beside || Spot(api, mod, town, npc) is not { } to) continue;
            if (!ChestMaker.Move(api, town, npc.OwnChest, to)) continue;
            town.Owned.Remove(to);
            town.Storage.Remove(to);
            npc.OwnChest = to;
        }
        if (ChestMaker.StoreShort(api.World, town)) return;   // the town's own stores come first
        foreach (var npc in town.Npcs.Where(n => !n.HasOwnChest))
        {
            if (Spot(api, mod, town, npc) is not { } spot) continue;
            var from = new Vec3d(spot.X, spot.Y, spot.Z);
            if (TownStorage.FindNearest(api.World, town, from, s => ChestMaker.TierOf(s) > 0) is not { } found
                || TownStorage.Inventory(api.World, found.storage) is not { } inv) return;
            // The plainest spare one: the better ones go to the stores
            var slot = inv.Where(s => ChestMaker.TierOf(s.Itemstack) > 0).OrderBy(s => ChestMaker.TierOf(s.Itemstack)).First();
            var pos = new BlockPos(spot.X, spot.Y, spot.Z);
            ba.SetBlock(slot.Itemstack!.Block.BlockId, pos, slot.Itemstack);
            if (ba.GetBlockEntity(pos) is not IBlockEntityContainer) return;
            ba.TriggerNeighbourBlockUpdate(pos);
            slot.TakeOut(1);
            slot.MarkDirty();
            npc.OwnChest = spot;
            npc.HasOwnChest = true;
            api.Logger.Notification("[VintageTowns] {0}: a chest was set down by {1}'s bed at {2}", town.Name, npc.Name, spot);
        }
    }
}
