using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// A townsperson left inside a block cannot walk at all, and ends up being moved as if stuck. This steps them up on top of it.
/// </summary>
public static class Unbury
{
    /// <summary>Anyone whose middle is inside a full block at this column, from <paramref name="p"/> upward, is put on top of it.</summary>
    public static void Above(IWorldAccessor world, BlockPos p)
    {
        foreach (var e in world.GetEntitiesAround(p.ToVec3d().Add(0.5, 0.5, 0.5), 2, 2, e => e is EntityTownsperson { Alive: true }))
            if ((int)Math.Floor(e.Pos.X) == p.X && (int)Math.Floor(e.Pos.Z) == p.Z) Lift(world, e);
    }

    public static void Lift(IWorldAccessor world, Entity e)
    {
        var ba = world.BlockAccessor;
        var at = e.Pos.XYZ;
        var cell = new BlockPos((int)Math.Floor(at.X), (int)Math.Floor(at.Y + 0.05), (int)Math.Floor(at.Z));
        double top = 0;
        foreach (var box in ba.GetBlock(cell).GetCollisionBoxes(ba, cell) ?? Array.Empty<Cuboidf>())
            if (at.X - cell.X > box.X1 && at.X - cell.X < box.X2 && at.Z - cell.Z > box.Z1 && at.Z - cell.Z < box.Z2 && box.Y2 > top) top = box.Y2;
        if (top < 0.95 || top > 1.05 || at.Y - cell.Y > top - 0.1) return;   // not inside anything, or already standing on it
        for (int up = 1; up <= 2; up++)
        {
            var above = cell.UpCopy(up);
            if ((ba.GetBlock(above).GetCollisionBoxes(ba, above)?.Length ?? 0) > 0) return;   // no room there
        }
        e.TeleportToDouble(at.X, cell.Y + top, at.Z);
    }
}
