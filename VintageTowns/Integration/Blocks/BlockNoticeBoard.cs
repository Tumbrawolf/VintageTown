using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VintageTowns.Integration.Blocks;

/// <summary>A town's notice board (decision 741): using it shows what the town wants and how it is getting on.</summary>
public class BlockNoticeBoard : Block
{
    public const string ClassName = "VintageTowns.BlockNoticeBoard";

    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        if (world.Side == EnumAppSide.Server && byPlayer is IServerPlayer player && world.Api is ICoreServerAPI api)
            NoticeWork.Open(api, player, blockSel.Position, "");
        return true;
    }
}
