using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VintageTowns.Integration.Blocks;

/// <summary>A town's market stall (decision 624): using it opens the trading window.</summary>
public class BlockStall : Block
{
    public const string ClassName = "VintageTowns.BlockStall";

    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        if (world.Side == EnumAppSide.Server && byPlayer is IServerPlayer player && world.Api is ICoreServerAPI api)
            MarketWork.Open(api, player, blockSel.Position, "");
        return true;
    }
}
