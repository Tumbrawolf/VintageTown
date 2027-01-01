using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>One kind of goods to a chest in the storage shed (decision 417).</summary>
public static class ShedSort
{
    public static bool InShed(TownData town, BlockCoord c) => town.Standing().Any(b => b.Building == Design.Shed.Key
        && c.X >= b.Area.X && c.X < b.Area.X + b.Area.Width && c.Z >= b.Area.Z && c.Z < b.Area.Z + b.Area.Depth);

    public static string KindOf(ItemStack s) => GoodsKind.Of(s.Collectible.Code.Path, s.Collectible.Tool != null);

    /// <summary>A chest's kind: the word on its label if a player wrote one, else what mostly fills it.</summary>
    public static string ChestKind(IWorldAccessor world, BlockCoord at, IInventory inv)
    {
        if (world.BlockAccessor.GetBlockEntity(new BlockPos(at.X, at.Y, at.Z)) is { } be && be.Block.Code.Path.StartsWith("labeledchest"))
        {
            var tree = new TreeAttribute();
            be.ToTreeAttributes(tree);
            if (GoodsKind.Labelled(tree.GetString("text")) is { Length: > 0 } said) return said;
        }
        return GoodsKind.Holding(inv.Where(s => !s.Empty).Select(s => KindOf(s.Itemstack!)));
    }

    /// <summary>How well this chest suits these goods; chests outside the shed are all alike.</summary>
    public static int Rank(IWorldAccessor world, TownData town, BlockCoord at, IInventory inv, ItemStack? goods) =>
        goods == null || !InShed(town, at) ? 1 : GoodsKind.Suits(ChestKind(world, at, inv), KindOf(goods));
}
