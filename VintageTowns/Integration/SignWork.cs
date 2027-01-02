using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>Puts a named sign by the door of each finished building, free (decision 456). Once only: a sign taken away stays away.</summary>
public static class SignWork
{
    public static void Run(ICoreServerAPI api, TownData town, SiteWork? sites)
    {
        var ba = api.World.BlockAccessor;
        foreach (var b in town.Built.Append(town.Site))
        {
            if (b == null || b.Level == 0 || b.Stakes.Count > 0) continue;
            if (b == town.Site && !b.Signed && sites?.HasWork(town) != false) continue;
            var area = new Rect(b.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth);
            var (dx, dz, _) = WallPlan.DoorsOf(area, (Facing)b.Faces)[0];
            var door = new BlockPos(dx, b.Level + 1, dz);
            var (x, z, outX, outZ) = SignPlan.Spot(area, (Facing)b.Faces);
            if (ba.GetChunkAtBlockPos(door) == null || ba.GetChunkAtBlockPos(new BlockPos(x, b.Level, z)) == null) continue;
            string title = SignPlan.Title(Design.Of(b.Building));

            // On the wall beside the door (decision 474); a sign on a post stands in the grass where it can't be read
            var onWall = new BlockPos(x, b.Level + 2, z);
            var wall = ba.GetBlock(new BlockPos(x - outX, b.Level + 2, z - outZ));
            string side = outX > 0 ? "west" : outX < 0 ? "east" : outZ > 0 ? "north" : "south";   // where the wall is
            bool hasWall = wall.SideSolid[BlockFacing.FromNormal(new Vec3i(outX, 0, outZ)).Index];

            BlockPos? post = null;
            if (b.Signed)
            {
                // Signs put on the ground before this move to the wall; anyone's own sign, or none, is left as it is
                if (!hasWall) continue;
                for (int y = b.Level + 2; y >= b.Level - 1 && post == null; y--)
                {
                    var at = new BlockPos(x, y, z);
                    if (ba.GetBlock(at).Code?.Path.StartsWith("sign-ground-") == true && TextOf(ba.GetBlockEntity(at)) == title) post = at;
                }
                if (post == null) continue;
            }
            else if (ba.GetBlock(door).Code?.Path.StartsWith("door-") != true) continue;   // not finished yet

            var sign = api.World.GetBlock(new AssetLocation(hasWall ? "game:sign-wall-" + side : "game:sign-ground-north"));
            if (sign == null) return;
            if (hasWall)
            {
                if (!RoadWork.Clearable(ba.GetBlock(onWall))) continue;
                if (post != null) ba.SetBlock(0, post);
                Place(api, sign, onWall, title, outX, outZ);
                b.Signed = true;
            }
            else
                // No wall to hang it on: on the ground there, which may sit a block above or below the floor
                for (int y = b.Level + 2; y >= b.Level - 1; y--)
                {
                    var at = new BlockPos(x, y, z);
                    if (!ba.GetBlock(at.DownCopy()).SideSolid[BlockFacing.UP.Index] || !RoadWork.Clearable(ba.GetBlock(at))) continue;
                    Place(api, sign, at, title, outX, outZ);
                    b.Signed = true;
                    break;
                }
            // Grass and the like in front of it goes, so it can be read
            for (int y = b.Level + 1; y <= b.Level + 2 && b.Signed; y++)
            {
                var front = new BlockPos(x + outX, y, z + outZ);
                var there = ba.GetBlock(front);
                if (there.Id != 0 && there.EntityClass == null && RoadWork.Clearable(there)) ba.SetBlock(0, front);
            }
        }
    }

    private static string? TextOf(BlockEntity? be)
    {
        if (be == null) return null;
        var tree = new TreeAttribute();
        be.ToTreeAttributes(tree);
        return tree.GetString("text");
    }

    internal static void Place(ICoreServerAPI api, Block sign, BlockPos at, string title, int outX, int outZ)
    {
        var ba = api.World.BlockAccessor;
        ba.SetBlock(sign.BlockId, at);
        if (ba.GetBlockEntity(at) is not { } be) return;
        var tree = new TreeAttribute();
        be.ToTreeAttributes(tree);
        tree.SetString("text", title);
        tree.SetInt("color", ColorUtil.BlackArgb);
        tree.SetFloat("meshAngle", (float)Math.Atan2(outX, outZ));   // a post faces away from the building
        be.FromTreeAttributes(tree, api.World);
        be.MarkDirty(true);
    }
}
