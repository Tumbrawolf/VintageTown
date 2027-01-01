using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// The stores in the work buildings (decision 615): a chest in each that takes only that building's kind of goods, and ground
/// stacks of firewood and sticks in the lumberyard.
/// </summary>
public static class HouseStores
{
    private static Rect RectOf(RectData r) => new(r.X, r.Z, r.Width, r.Depth);

    /// <summary>The work building this spot is in, or "".</summary>
    public static string HouseOf(TownData town, BlockCoord at) =>
        town.Standing().FirstOrDefault(b => Design.Of(b.Building).IsWork && b.Building != "longhouse" && RectOf(b.Area).Contains(at.X, at.Z))?.Building ?? "";

    private static readonly System.Collections.Generic.Dictionary<string, (string who, long until)> claims = new();
    private const long ClaimMs = 5 * 60_000;

    /// <summary>One person at a time sees to a building's chest, or everybody sets out with one for the same spot.</summary>
    public static void Claim(IWorldAccessor world, TownData town, BlockCoord spot, string who) =>
        claims[$"{town.Id}:{HouseOf(town, spot)}"] = (who, world.ElapsedMilliseconds + ClaimMs);

    /// <summary>Somewhere for a chest in a work building that stands without one, and that nobody else is seeing to.</summary>
    public static BlockCoord? Spot(IWorldAccessor world, TownData town, string who = "")
    {
        var ba = world.BlockAccessor;
        foreach (var b in town.Standing().Where(b => b.Level != 0 && Design.Of(b.Building).IsWork))
        {
            if (town.Storage.Any(c => HouseOf(town, c) == b.Building)) continue;
            if (claims.TryGetValue($"{town.Id}:{b.Building}", out var claim) && claim.who != who && claim.until > world.ElapsedMilliseconds) continue;
            var design = Design.Of(b.Building);
            var area = RectOf(b.Area);
            var faces = (Facing)b.Faces;
            bool alongX = faces is Facing.North or Facing.South;
            int along = alongX ? area.Width : area.Depth, across = alongX ? area.Depth : area.Width;
            // From the far end back, by the long walls, clear of the doorway and the beds
            for (int a = along - 2; a >= 1; a--)
            {
                if (a == along / 2 || design.BedsAlong.Contains(a)) continue;
                foreach (int c in new[] { 1, across - 2 })
                {
                    var p = alongX ? new BlockPos(area.X + a, b.Level + 1, area.Z + c) : new BlockPos(area.X + c, b.Level + 1, area.Z + a);
                    if (ba.GetChunkAtBlockPos(p) == null) continue;
                    if (ba.GetBlock(p).Replaceable >= 6000 && ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) return new BlockCoord(p.X, p.Y, p.Z);
                }
            }
        }
        return null;
    }

    /// <summary>The lumberyard's places for firewood and sticks, along the wall away from its door.</summary>
    public static void Furnish(ICoreServerAPI api, TownData town)
    {
        if (town.Standing().FirstOrDefault(b => b.Building == Design.Lumberyard.Key && b.Level != 0) is not { } b) return;
        var area = RectOf(b.Area);
        if (api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(area.MidX, b.Level, area.MidZ)) == null) return;
        var faces = (Facing)b.Faces;
        BlockCoord At(int a) => faces switch
        {
            Facing.South => new(area.X + a, b.Level + 1, area.Z + 1),
            Facing.North => new(area.X + a, b.Level + 1, area.MaxZ - 1),
            Facing.East => new(area.X + 1, b.Level + 1, area.Z + a),
            _ => new(area.MaxX - 1, b.Level + 1, area.Z + a),
        };
        foreach (var (goods, from) in new[] { ("firewood", 1), ("sticks", 4) })
            if (ShedWork.MarkStore(town, At(from), At(from + 1), goods))
                TownRegistry.Record(town, api.World.Calendar.TotalDays, $"The lumberyard has a place for {goods}.");
    }
}
