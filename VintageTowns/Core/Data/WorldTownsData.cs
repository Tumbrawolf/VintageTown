using System.Collections.Generic;
using ProtoBuf;

namespace VintageTowns.Core.Data;

/// <summary>
/// Everything Vintage Towns saves for one world. Versioned: see Persistence/Migrations.cs.
/// Never remove or renumber ProtoMember fields; add new ones and migrate.
/// </summary>
[ProtoContract]
public class WorldTownsData
{
    [ProtoMember(1)]
    public int SchemaVersion { get; set; }

    [ProtoMember(2)]
    public List<TownData> Towns { get; set; } = new();
}
