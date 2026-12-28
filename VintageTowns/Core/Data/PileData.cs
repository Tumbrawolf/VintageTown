using System.Collections.Generic;
using ProtoBuf;

namespace VintageTowns.Core.Data;

/// <summary>
/// A town's building pile (decisions 402 to 404): a chest for goods that cannot lie on the ground, and a row of cells where goods the game
/// already stacks on the ground (sticks, planks, thatch, shingles, firewood and the like) lie in ground stacks.
/// </summary>
[ProtoContract]
public class PileData
{
    [ProtoMember(1)] public BlockCoord Chest { get; set; }
    [ProtoMember(2)] public List<BlockCoord> Cells { get; set; } = new();
    /// <summary>What the pile is for ("longhouse"); picks the parts list.</summary>
    [ProtoMember(3)] public string Building { get; set; } = "longhouse";
    /// <summary>The corner of the site it stands beside (decision 469); both 0 = not yet noted.</summary>
    [ProtoMember(4)] public int SiteX { get; set; }
    [ProtoMember(5)] public int SiteZ { get; set; }
}
