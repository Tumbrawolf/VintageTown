using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// Buries a town's dead (decision 700): a fenced plot on open ground at the edge of town, and a sign for each with their name and
/// the year. The fence and signs cost the town nothing.
/// </summary>
public static class GraveWork
{
    private const int Nearest = 24, Farthest = 90, Uneven = 1;

    private static readonly Dictionary<string, int> none = new();

    public static void Run(ICoreServerAPI api, TownData town, Func<List<Rect>> taken)
    {
        if (town.Graves.All(g => g.Marked)) return;
        var ba = api.World.BlockAccessor;
        if (town.Graveyard == null)
        {
            // Looking over all that ground is slow: when there is none, try again tomorrow
            int today = (int)api.World.Calendar.TotalDays;
            if (none.TryGetValue(town.Id, out int day) && day == today) return;
            var used = taken();
            // Room to grow if there is any, else enough for the graves there are
            if ((Find(ba, town, used, Graveyard.MostDepth) ?? Find(ba, town, used, Graveyard.Depth(town.Graves.Count))) is not { } found)
            {
                if (!none.ContainsKey(town.Id)) api.Logger.Notification("[VintageTowns] {0}: no level ground for a graveyard yet", town.Name);
                none[town.Id] = today;
                return;
            }
            town.Graveyard = new RectData { X = found.X, Z = found.Z, Width = found.Width, Depth = found.Depth };
            api.Logger.Notification("[VintageTowns] {0}: a graveyard is laid out at {1}", town.Name, found);
        }
        var yard = town.Graveyard;
        if (ba.GetChunkAtBlockPos(new BlockPos(yard.X, town.Center.Y, yard.Z)) == null
            || ba.GetChunkAtBlockPos(new BlockPos(yard.X + Graveyard.Width - 1, town.Center.Y, yard.Z + Graveyard.MostDepth - 1)) == null) return;

        Fence(api, town, yard, Math.Min(town.Graves.Count, Graveyard.Holds));
        int year = Math.Max(1, api.World.Calendar.DaysPerYear);
        for (int i = 0; i < town.Graves.Count && i < Graveyard.Holds; i++)
        {
            var grave = town.Graves[i];
            if (grave.Marked) continue;
            var (dx, dz) = Graveyard.Spot(i);
            var at = Above(ba, yard.X + dx, yard.Z + dz);
            if (api.World.GetBlock(new AssetLocation("game:sign-ground-north")) is not { } sign || !RoadWork.Clearable(ba.GetBlock(at))) continue;
            ba.SetBlock(sign.BlockId, at);
            Write(api, ba, at, grave.Name + "\n" + (grave.Cause == "" ? "" : "died of " + grave.Cause + "\n") + "year " + ((grave.Day - (int)town.FoundedTotalDays) / year + 1));
            grave.Marked = true;
        }
    }

    /// <summary>The posts round the yard as it now needs to be; those of a shorter yard's far side are taken up first.</summary>
    private static void Fence(ICoreServerAPI api, TownData town, RectData yard, int graves)
    {
        var ba = api.World.BlockAccessor;
        int depth = Graveyard.Depth(graves);
        var wanted = Graveyard.Fence(depth).ToDictionary(p => (p.dx, p.dz));
        for (int dx = 1; dx < Graveyard.Width - 1; dx++)
            for (int dz = 1; dz < depth - 1; dz++)
            {
                var at = Above(ba, yard.X + dx, yard.Z + dz);
                if (ba.GetBlock(at).Code?.Path.StartsWith("roughhewnfence") == true) ba.SetBlock(0, at);
            }
        string wood = "oak";
        foreach (var (dx, dz, shape, gate) in wanted.Values)
        {
            var at = Above(ba, yard.X + dx, yard.Z + dz);
            string code = gate ? $"game:roughhewnfencegate-{wood}-{shape}-closed-free" : $"game:roughhewnfence-{wood}-{shape}-free";
            if (api.World.GetBlock(new AssetLocation(code)) is not { } post) continue;
            var there = ba.GetBlock(at);
            if (there.Id == post.Id || there.Code?.Path.StartsWith("roughhewnfencegate") == true) continue;
            if (there.Code?.Path.StartsWith("roughhewnfence") != true && !RoadWork.Clearable(there)) continue;
            ba.SetBlock(post.BlockId, at);
        }
    }

    /// <summary>The first air over the ground there, our own posts and signs not counted as ground.</summary>
    private static BlockPos Above(IBlockAccessor ba, int x, int z)
    {
        var at = new BlockPos(x, ba.GetTerrainMapheightAt(new BlockPos(x, 1, z)) + 1, z);
        while (ba.GetBlock(at.DownCopy()).Code?.Path is { } p && (p.StartsWith("roughhewnfence") || p.StartsWith("sign-"))) at.Down();
        return at;
    }

    /// <summary>The nearest open, dry, level ground outside the town that nothing else has claimed.</summary>
    private static Rect? Find(IBlockAccessor ba, TownData town, List<Rect> taken, int depth)
    {
        int cx = town.Center.X, cz = town.Center.Z;
        var spots = new List<(int x, int z)>();
        for (int x = cx - Farthest; x <= cx + Farthest; x += 4)
            for (int z = cz - Farthest; z <= cz + Farthest; z += 4)
                if (Math.Max(Math.Abs(x - cx), Math.Abs(z - cz)) >= Nearest) spots.Add((x, z));
        foreach (var (x, z) in spots.OrderBy(s => (long)(s.x - cx) * (s.x - cx) + (long)(s.z - cz) * (s.z - cz)))
        {
            var area = new Rect(x, z, Graveyard.Width, depth);
            if (!taken.Any(r => r.Overlaps(area, 2)) && Open(ba, area)) return area;
        }
        return null;
    }

    private static bool Open(IBlockAccessor ba, Rect area)
    {
        int low = int.MaxValue, high = int.MinValue;
        var p = new BlockPos(0, 0, 0);
        for (int x = area.X - 1; x <= area.MaxX + 1; x++)
            for (int z = area.Z - 1; z <= area.MaxZ + 1; z++)
            {
                if (ba.GetChunkAtBlockPos(p.Set(x, 1, z)) == null) return false;
                int top = ba.GetTerrainMapheightAt(p);
                p.Set(x, top, z);
                if (!MineWork.Ground(ba.GetBlock(p).Code?.Path ?? "") || ba.GetBlock(p.UpCopy(), BlockLayersAccess.Fluid).Id != 0) return false;
                if (!RoadWork.Clearable(ba.GetBlock(p.UpCopy()))) return false;
                low = Math.Min(low, top);
                high = Math.Max(high, top);
                if (high - low > Uneven) return false;
            }
        return true;
    }

    private static void Write(ICoreServerAPI api, IBlockAccessor ba, BlockPos at, string text)
    {
        if (ba.GetBlockEntity(at) is not { } be) return;
        var tree = new TreeAttribute();
        be.ToTreeAttributes(tree);
        tree.SetString("text", text);
        tree.SetInt("color", ColorUtil.BlackArgb);
        be.FromTreeAttributes(tree, api.World);
        be.MarkDirty(true);
    }
}
