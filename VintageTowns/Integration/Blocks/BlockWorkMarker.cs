using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VintageTowns.Integration.Blocks;

/// <summary>
/// A work-area corner marker (variant "job": forestry, ...). Tells <see cref="MarkerService"/>
/// when it's placed or removed; the service links it to the nearest town.
/// </summary>
public class BlockWorkMarker : Block
{
    public const string ClassName = "VintageTowns.BlockWorkMarker";

    public string Job => Variant["job"] ?? "";

    public override bool DoPlaceBlock(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel, ItemStack byItemStack)
    {
        bool placed = base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack);
        if (placed && world.Side == EnumAppSide.Server)
        {
            Service(world)?.OnPlaced(blockSel.Position, Job, byPlayer as IServerPlayer);
        }
        return placed;
    }

    public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos)
    {
        if (world.Side == EnumAppSide.Server) Service(world)?.OnRemoved(pos);
        base.OnBlockRemoved(world, pos);
    }

    private static MarkerService? Service(IWorldAccessor world) =>
        world.Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Markers;
}
