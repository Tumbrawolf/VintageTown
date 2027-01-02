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
    /// <summary>The game hour by which they must be tended, or 0 when they are not down (decision 609).</summary>
    [ProtoMember(40)] public double DownUntilHour { get; set; }

    /// <summary>The game day they are up and about again after being tended.</summary>
    [ProtoMember(41)] public double RecoverUntilDay { get; set; }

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

    // Saved fields below start at zero on purpose: protobuf doesn't write a zero, so a field whose
    // starting value isn't zero would come back wrong after a save.

    /// <summary>Set by /vt npc job: the planner leaves this person's job alone.</summary>
    [ProtoMember(10)]
    public bool JobPinned { get; set; }

    /// <summary>Game day their main job last changed (by the planner or an admin); 0 = never.</summary>
    [ProtoMember(11)]
    public double JobSetDay { get; set; }

    /// <summary>0 to 100 (docs/MORALE.md). Only meaningful once <see cref="Steadiness"/> is set.</summary>
    [ProtoMember(12)]
    public double Mood { get; set; }

    /// <summary>Natural leaning, about -20 (gloomy) to 20 (cheerful). Set once.</summary>
    [ProtoMember(13)]
    public double Nature { get; set; }

    /// <summary>0.6 (takes things hard) to 1.4 (unshaken). 0 = not yet rolled (made before moods existed).</summary>
    [ProtoMember(14)]
    public double Steadiness { get; set; }

    /// <summary>Days in a row they've gone to bed a day or more without food.</summary>
    [ProtoMember(15)]
    public int DaysShort { get; set; }

    /// <summary>Game day they're skipping work, plus one; 0 = working.</summary>
    [ProtoMember(16)]
    public int OffOnDayPlusOne { get; set; }

    /// <summary>Things that happened to them, fading by half every two weeks.</summary>
    [ProtoMember(17)]
    public List<MoodMemory> Memories { get; set; } = new();

    /// <summary>The work they were given for <see cref="DutyDay"/>: their own job, or one they're helping with. Empty = none.</summary>
    [ProtoMember(18)]
    public string DutyJob { get; set; } = "";

    /// <summary>The game day the duty is for; it lapses after that day.</summary>
    [ProtoMember(19)]
    public int DutyDay { get; set; }

    /// <summary>Test aid: the mood was set by hand and stays where it is (no daily drift) until freed.</summary>
    [ProtoMember(21)]
    public bool MoodPinned { get; set; }

    /// <summary>Out exploring. Where they are and are heading is kept, so the land there stays loaded even after a restart.</summary>
    [ProtoMember(22)] public bool Away { get; set; }
    [ProtoMember(23)] public int AwayX { get; set; }
    [ProtoMember(24)] public int AwayZ { get; set; }
    [ProtoMember(25)] public int AheadX { get; set; }
    [ProtoMember(26)] public int AheadZ { get; set; }
    [ProtoMember(27)] public double AwaySince { get; set; }
    /// <summary>Days the food they took allows.</summary>
    [ProtoMember(28)] public int PackedDays { get; set; }

    /// <summary>The game day they last got back, plus one; they stay in that day.</summary>
    /// <summary>Told to set out now, whatever the hour or the rest day. Not saved.</summary>
    public bool SendOut { get; set; }

    [ProtoMember(29)] public int BackOnDayPlusOne { get; set; }

    /// <summary>The trip they are on, so a restart does not end it (decision 460).</summary>
    [ProtoMember(30)] public TripData? Trip { get; set; }

    /// <summary>The chest by their bed (decision 507).</summary>
    [ProtoMember(31)] public bool HasOwnChest { get; set; }
    [ProtoMember(32)] public BlockCoord OwnChest { get; set; }

    /// <summary>Where they were last seen out of town, so that land is loaded for them after a restart; both 0 when at home.</summary>
    [ProtoMember(33)] public int OutX { get; set; }
    [ProtoMember(34)] public int OutZ { get; set; }

    /// <summary>
    /// Test aid (decision 569): does their own job and nothing else, needs no food and is not counted by the planner, so a
    /// run measures what the job alone brings in.
    /// </summary>
    [ProtoMember(35)] public bool OnTrial { get; set; }

    /// <summary>The game day a hunter last tried their luck on an empty ground, plus one (decision 573).</summary>
    [ProtoMember(36)] public int ForagedOnDayPlusOne { get; set; }

    /// <summary>The warm coat the tailor made them: leather, linen or none (decision 579).</summary>
    [ProtoMember(37)] public string Coat { get; set; } = "";
    /// <summary>They have taken a bowl of their own to eat from (decision 595).</summary>
    [ProtoMember(38)] public bool HasBowl { get; set; }
    /// <summary>The armour they have put on, by item code path (decision 597).</summary>
    [ProtoMember(39)] public List<string> Armour { get; set; } = new();

    /// <summary>The family name (decision 640); a couple shares one.</summary>
    [ProtoMember(42)] public string Family { get; set; } = "";

    /// <summary>The id of this person's partner, "" while single.</summary>
    [ProtoMember(43)] public string PartnerId { get; set; } = "";

    /// <summary>The day the couple paired.</summary>
    [ProtoMember(44)] public int PairedDay { get; set; }

    /// <summary>Whether this person has a family house.</summary>
    [ProtoMember(45)] public bool HasHome { get; set; }

    /// <summary>The corner of the family's hut.</summary>
    [ProtoMember(46)] public BlockCoord Home { get; set; }

    /// <summary>Not yet grown (decision 642).</summary>
    [ProtoMember(47)] public bool Child { get; set; }

    /// <summary>The day a child was born.</summary>
    [ProtoMember(48)] public int BornDay { get; set; }

    /// <summary>The ids of a child's parents.</summary>
    /// <summary>Sheltering for the winter: the town whose camp they came from; empty otherwise.</summary>
    [ProtoMember(50)]
    public string Guest { get; set; } = "";
    /// <summary>A guest who came from a camp's own outcasts, not from a town.</summary>
    [ProtoMember(51)]
    public bool Outsider { get; set; }
    /// <summary>What they think of each player they know of, from -100 to 100 (docs/STANDING.md).</summary>
    [ProtoMember(52)]
    public System.Collections.Generic.Dictionary<string, float> Opinions { get; set; } = new();
    /// <summary>Players who killed one of their family: never thought of better than Wary.</summary>
    [ProtoMember(53)]
    public System.Collections.Generic.List<string> Grudges { get; set; } = new();

    /// <summary>What they want for themselves just now (Wants), and the day it was chosen or last met.</summary>
    [ProtoMember(54)] public string Want { get; set; } = "";
    [ProtoMember(55)] public int WantDay { get; set; }

    [ProtoMember(49)] public List<string> Parents { get; set; } = new();

    /// <summary>On a trip long enough that they sleep where they are (decision 437).</summary>
    public bool Camping => Away && PackedDays > 1;

    /// <summary>The need that work answers, for display.</summary>
    [ProtoMember(20)]
    public string DutyNeed { get; set; } = "";
}

/// <summary>An explorer's trip: the way out, the way walked, and what has been seen and not yet told.</summary>
[ProtoContract]
public class TripData
{
    [ProtoMember(1)] public List<BlockCoord> Trail { get; set; } = new();
    [ProtoMember(2)] public List<BlockCoord> Route { get; set; } = new();
    [ProtoMember(3)] public int Leg { get; set; }
    [ProtoMember(4)] public bool Homeward { get; set; }
    [ProtoMember(5)] public List<TownFind> Seen { get; set; } = new();
    /// <summary>The trace a prospector is checking; no kind = none.</summary>
    [ProtoMember(6)] public string AimKind { get; set; } = "";
    [ProtoMember(7)] public BlockCoord Aim { get; set; }
    /// <summary>The kind of camp site this trip works at; none = scouting or prospecting.</summary>
    [ProtoMember(8)] public string CampKind { get; set; } = "";
    [ProtoMember(9)] public BlockCoord CampAt { get; set; }
}

[ProtoContract]
public class CampData
{
    [ProtoMember(1)] public string Kind { get; set; } = "";
    /// <summary>Where the scout put it: what the camp is known by.</summary>
    [ProtoMember(2)] public BlockCoord At { get; set; }
    /// <summary>Where the sleeper lies, once a place has been chosen.</summary>
    [ProtoMember(3)] public BlockCoord Spot { get; set; }
    [ProtoMember(4)] public bool Sited { get; set; }
    [ProtoMember(5)] public bool HasChest { get; set; }
    [ProtoMember(6)] public BlockCoord Chest { get; set; }
    [ProtoMember(7)] public double QuietUntil { get; set; }
}

/// <summary>Something that lifted or lowered a person's spirits, fading over time.</summary>
[ProtoContract]
public class MoodMemory
{
    [ProtoMember(1)] public double Day { get; set; }

    /// <summary>Effect on the day it happened; halves every <see cref="VintageTowns.Core.Morale.MemoryHalfLifeDays"/> days.</summary>
    [ProtoMember(2)] public double Effect { get; set; }

    [ProtoMember(3)] public string What { get; set; } = "";
}
