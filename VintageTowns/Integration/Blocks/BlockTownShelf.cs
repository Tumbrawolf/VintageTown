using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VintageTowns.Integration.Blocks;

/// <summary>A town's shelf of books (decision 682): using it reads them; none can be taken down.</summary>
public class BlockTownShelf : Block
{
    public const string ClassName = "VintageTowns.BlockTownShelf";

    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        if (world.Side == EnumAppSide.Server && byPlayer is IServerPlayer player && world.Api is ICoreServerAPI api)
            LibraryWork.Read(api, player, blockSel.Position);
        return true;
    }
}
