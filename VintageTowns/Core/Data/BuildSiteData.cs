using System.Collections.Generic;
using ProtoBuf;

namespace VintageTowns.Core.Data;

/// <summary>A staked-out building: its footprint and the stake blocks at its corners (decisions 372, 379 and 408).</summary>
[ProtoContract]
public class BuildSiteData
{
    [ProtoMember(1)] public string Building { get; set; } = "longhouse";
    [ProtoMember(2)] public RectData Area { get; set; } = new();
    /// <summary>The side the door is on (Core/Layout Facing).</summary>
    [ProtoMember(3)] public int Faces { get; set; }
    [ProtoMember(4)] public List<BlockCoord> Stakes { get; set; } = new();
    /// <summary>The floor's height; 0 until worked out.</summary>
    [ProtoMember(5)] public int Level { get; set; }
    /// <summary>The townsperson appointed to build.</summary>
    [ProtoMember(6)] public string BuilderId { get; set; } = "";
    /// <summary>A second builder, in a town big enough to spare one (decision 416).</summary>
    [ProtoMember(7)] public string SecondBuilderId { get; set; } = "";
    /// <summary>Its sign has been put up (decision 456).</summary>
    [ProtoMember(8)] public bool Signed { get; set; }
    /// <summary>The whole plot, when a mound on it is taken off down to the floor's level (decision 545); null otherwise.</summary>
    [ProtoMember(9)] public RectData? Cut { get; set; }
    /// <summary>The yard beside a work building (decision 615); null when it has none.</summary>
    [ProtoMember(10)] public RectData? Yard { get; set; }
}
