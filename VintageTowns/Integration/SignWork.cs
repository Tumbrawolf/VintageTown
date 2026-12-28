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

/// <summary>Puts a named sign out front of each finished building, free (decision 456). Once only: a sign taken away stays away.</summary>
public static class SignWork
{
    public static void Run(ICoreServerAPI api, TownData town, SiteWork? sites)
    {
        var ba = api.World.BlockAccessor;
        foreach (var b in town.Built.Append(town.Site))
        {
            if (b == null || b.Signed || b.Level == 0 || b.Stakes.Count > 0) continue;
            if (b == town.Site && sites?.HasWork(town) != false) continue;
            var area = new Rect(b.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth);
            var (dx, dz, _) = WallPlan.DoorsOf(area, (Facing)b.Faces)[0];
            var door = new BlockPos(dx, b.Level + 1, dz);
            var (x, z, outX, outZ) = SignPlan.Spot(area, (Facing)b.Faces);
            if (ba.GetChunkAtBlockPos(door) == null || ba.GetChunkAtBlockPos(new BlockPos(x, b.Level, z)) == null) continue;
            if (ba.GetBlock(door).Code?.Path.StartsWith("door-") != true) continue;   // not finished yet

            var sign = api.World.GetBlock(new AssetLocation("game:sign-ground-north"));
            if (sign == null) return;
            // On the ground there, which may sit a block above or below the floor
            for (int y = b.Level + 2; y >= b.Level - 1; y--)
            {
                var at = new BlockPos(x, y, z);
                if (!ba.GetBlock(at.DownCopy()).SideSolid[BlockFacing.UP.Index] || !RoadWork.Clearable(ba.GetBlock(at))) continue;
                ba.SetBlock(sign.BlockId, at);
                if (ba.GetBlockEntity(at) is { } be)
                {
                    var tree = new TreeAttribute();
                    be.ToTreeAttributes(tree);
                    tree.SetString("text", SignPlan.Title(Design.Of(b.Building)));
                    tree.SetInt("color", ColorUtil.BlackArgb);
                    tree.SetFloat("meshAngle", (float)Math.Atan2(outX, outZ));   // facing away from the building
                    be.FromTreeAttributes(tree, api.World);
                    be.MarkDirty(true);
                }
                b.Signed = true;
                break;
            }
        }
    }
}
