using System.Collections.Generic;
using ProtoBuf;

namespace VintageTowns.Core.Data;

/// <summary>A rectangle of land, saved.</summary>
[ProtoContract]
public class RectData
{
    [ProtoMember(1)] public int X { get; set; }
    [ProtoMember(2)] public int Z { get; set; }
    [ProtoMember(3)] public int Width { get; set; }
    [ProtoMember(4)] public int Depth { get; set; }
}

/// <summary>A planned lot, saved.</summary>
[ProtoContract]
public class LotData
{
    [ProtoMember(1)] public RectData Area { get; set; } = new();
    [ProtoMember(2)] public int Size { get; set; }
    [ProtoMember(3)] public int Faces { get; set; }
    [ProtoMember(4)] public int Level { get; set; }
    [ProtoMember(5)] public int LevelCost { get; set; }
    [ProtoMember(6)] public int Arm { get; set; }
    [ProtoMember(7)] public int Trees { get; set; }
    [ProtoMember(8)] public int Plants { get; set; }
    [ProtoMember(9)] public int Rubble { get; set; }
    [ProtoMember(10)] public bool Cut { get; set; }
}

/// <summary>A town's planned layout, saved with the town (see Core/Layout/TownLayout.cs).</summary>
[ProtoContract]
public class LayoutData
{
    [ProtoMember(1)] public bool Valid { get; set; }
    [ProtoMember(2)] public RectData Square { get; set; } = new();
    [ProtoMember(3)] public int SquareLevel { get; set; }
    [ProtoMember(4)] public bool SquareClean { get; set; }
    [ProtoMember(5)] public bool RoadAlongX { get; set; }
    [ProtoMember(6)] public List<RectData> Arms { get; set; } = new();
    [ProtoMember(7)] public List<int> ArmLow { get; set; } = new();
    [ProtoMember(8)] public List<int> ArmHigh { get; set; } = new();
    [ProtoMember(9)] public bool HasCivic { get; set; }
    [ProtoMember(10)] public RectData Civic { get; set; } = new();
    [ProtoMember(11)] public int CivicFaces { get; set; }
    [ProtoMember(12)] public int CivicLevel { get; set; }
    [ProtoMember(13)] public int CivicLevelCost { get; set; }
    [ProtoMember(14)] public List<LotData> Lots { get; set; } = new();
    [ProtoMember(15)] public List<string> Notes { get; set; } = new();
    /// <summary>In-game total days when it was planned.</summary>
    [ProtoMember(16)] public double PlannedTotalDays { get; set; }
    [ProtoMember(17)] public bool Streets { get; set; }
}
