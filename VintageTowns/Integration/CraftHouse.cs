using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// The craft workshop (decision 615): once it stands, crafters and the tailor do their making inside it, and the tanning barrels
/// stand along its walls. Without one, or where it cannot be walked to, they work where they are.
/// </summary>
public static class CraftHouse
{
    /// <summary>Towns whose workshop somebody could not get to, and when it is tried again.</summary>
    private static readonly Dictionary<string, long> shunned = new();

    private static BuildSiteData? House(IWorldAccessor world, TownData town)
    {
        var b = town.Built.Append(town.Site).FirstOrDefault(s => s is { Level: not 0 } && s.Building == Core.Building.Design.CraftHouse.Key);
        if (b == null || world.BlockAccessor.GetChunkAtBlockPos(new BlockPos(b.Area.X + b.Area.Width / 2, b.Level, b.Area.Z + b.Area.Depth / 2)) == null) return null;
        if (ReferenceEquals(b, town.Site) && world.Api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork?.HasWork(town) != false) return null;
        return b;
    }

    /// <summary>A floor cell of the room, counted along the ridge and across it.</summary>
    private static BlockCoord Cell(BuildSiteData b, int along, int across) =>
        b.Area.Width > b.Area.Depth ? new BlockCoord(b.Area.X + along, b.Level + 1, b.Area.Z + across) : new BlockCoord(b.Area.X + across, b.Level + 1, b.Area.Z + along);

    public static bool Holds(TownData town, BlockCoord at) => town.Built.Append(town.Site).Any(b => b is { } h && h.Building == Core.Building.Design.CraftHouse.Key
        && at.X >= h.Area.X && at.X < h.Area.X + h.Area.Width && at.Z >= h.Area.Z && at.Z < h.Area.Z + h.Area.Depth);

    /// <summary>A place to work down the middle of the room, each person keeping to their own so they do not stand in a heap.</summary>
    public static BlockCoord? Stand(IWorldAccessor world, TownData town, string who)
    {
        if (shunned.TryGetValue(town.Id, out var until) && until > world.ElapsedMilliseconds) return null;
        if (House(world, town) is not { } b) return null;
        int length = System.Math.Max(b.Area.Width, b.Area.Depth), across = System.Math.Min(b.Area.Width, b.Area.Depth) / 2;
        int places = length - 4, pick = (int)((uint)who.GetHashCode() % (uint)places);
        var ba = world.BlockAccessor;
        for (int i = 0; i < places; i++)
        {
            var c = Cell(b, 2 + (pick + i) % places, across);
            if (ba.GetBlock(new BlockPos(c.X, c.Y, c.Z)).Replaceable >= 6000) return c;
        }
        return null;
    }

    public static void CannotReach(IWorldAccessor world, TownData town) => shunned[town.Id] = world.ElapsedMilliseconds + 10 * 60_000;

    /// <summary>A free place for a tanning barrel, by the walls at the end away from the chest.</summary>
    public static BlockCoord? BarrelSpot(IWorldAccessor world, TownData town)
    {
        if (House(world, town) is not { } b) return null;
        int far = System.Math.Min(b.Area.Width, b.Area.Depth) - 2;
        var ba = world.BlockAccessor;
        foreach (var (along, across) in new[] { (1, 1), (1, far), (3, 1), (3, far) })
        {
            var c = Cell(b, along, across);
            var p = new BlockPos(c.X, c.Y, c.Z);
            if (ba.GetBlock(p).Replaceable >= 6000 && ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) return c;
        }
        return null;
    }

    /// <summary>A barrel set up outdoors before there was a workshop is brought in, once it stands empty.</summary>
    public static void MoveIn(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        foreach (var (use, barrel) in town.Barrels.ToList())
        {
            var at = barrel.At;
            var from = new BlockPos(at.X, at.Y, at.Z);
            if (Holds(town, at) || ba.GetChunkAtBlockPos(from) == null) continue;
            if (ba.GetBlockEntity(from) is not BlockEntityBarrel held || held.Sealed || held.Inventory.Any(s => !s.Empty)) continue;
            if (BarrelSpot(world, town) is not { } spot) return;
            int id = ba.GetBlock(from).BlockId;
            ba.SetBlock(0, from);
            ba.SetBlock(id, new BlockPos(spot.X, spot.Y, spot.Z));
            town.Barrels[use] = new Core.Data.BarrelSpot { At = spot };
            world.Logger.Notification("[VintageTowns] {0}: moved a tanning barrel into the workshop at {1}", town.Name, spot);
        }
    }
}
