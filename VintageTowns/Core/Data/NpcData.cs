using System.Collections.Generic;
using ProtoBuf;

namespace VintageTowns.Core.Data;

/// <summary>
/// One townsperson as the town knows them. Exists whether or not a real entity is spawned
/// (the abstract simulation works on this data alone).
/// </summary>
[ProtoContract]
public class NpcData
{
    [ProtoMember(1)]
    public string Id { get; set; } = "";

    [ProtoMember(2)]
    public string Name { get; set; } = "";

    /// <summary>Job code from the job definitions (e.g. "woodcutter"). Empty = no job yet.</summary>
    [ProtoMember(3)]
    public string Job { get; set; } = "";

    [ProtoMember(4)]
    public List<string> Traits { get; set; } = new();

    /// <summary>Id of the spawned entity, or 0 when the NPC only exists as data.</summary>
    [ProtoMember(5)]
    public long EntityId { get; set; }

    /// <summary>"male" or "female"; picks the entity variant.</summary>
    [ProtoMember(6)]
    public string Gender { get; set; } = "male";

    /// <summary>
    /// In-game total hours at which this NPC was last fully fed. Hunger is worked out from
    /// this, so it stays correct while the NPC isn't loaded (see Needs).
    /// </summary>
    [ProtoMember(7)]
    public double LastFedTotalHours { get; set; }

    [ProtoMember(8)]
    public bool HasBed { get; set; }

    /// <summary>Head block of the assigned bed; only meaningful when HasBed.</summary>
    [ProtoMember(9)]
    public BlockCoord Bed { get; set; }
}
