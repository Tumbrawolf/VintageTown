using System.Collections.Generic;
using ProtoBuf;

namespace VintageTowns.Core.Data;

/// <summary>
/// One town. Plain data only: no game API types, so Core stays independent of the game.
/// </summary>
[ProtoContract]
public class TownData
{
    [ProtoMember(1)]
    public string Id { get; set; } = "";

    [ProtoMember(2)]
    public string Name { get; set; } = "";

    [ProtoMember(3)]
    public BlockCoord Center { get; set; }

    /// <summary>In-game total days when the town was founded.</summary>
    [ProtoMember(4)]
    public double FoundedTotalDays { get; set; }

    [ProtoMember(5)]
    public List<string> Traits { get; set; } = new();

    [ProtoMember(6)]
    public List<NpcData> Npcs { get; set; } = new();

    /// <summary>Beds (head block) inside enclosed rooms, found by the last scan.</summary>
    [ProtoMember(7)]
    public List<BlockCoord> Beds { get; set; } = new();

    /// <summary>Storage containers found by the last scan.</summary>
    [ProtoMember(8)]
    public List<BlockCoord> Storage { get; set; } = new();

    [ProtoMember(9)]
    public double LastScanTotalHours { get; set; }

    /// <summary>How far (blocks, horizontally) the town reaches from its center.</summary>
    [ProtoMember(10)]
    public int Radius { get; set; } = 24;

    /// <summary>Work-area corner markers placed for this town (see WorkAreas).</summary>
    [ProtoMember(11)]
    public List<WorkMarker> Markers { get; set; } = new();

    /// <summary>Last crop grown on each farm plot ("x,y,z" -> crop type), for crop rotation.</summary>
    [ProtoMember(12)]
    public Dictionary<string, string> PlotCrops { get; set; } = new();

    /// <summary>
    /// Beds (head block) and storage that belong to the town. Only these are used, so townspeople leave
    /// a player's own bed and chests alone.
    /// </summary>
    [ProtoMember(13)]
    public List<BlockCoord> Owned { get; set; } = new();

    /// <summary>In-game total hours when a player was last near enough for townspeople to move. 0 = never yet.</summary>
    [ProtoMember(14)]
    public double LastAwakeTotalHours { get; set; }

    /// <summary>Notable events, oldest first (see TownRegistry.Record).</summary>
    [ProtoMember(15)]
    public List<HistoryEntry> History { get; set; } = new();

    /// <summary>The stores on each of the last few days, oldest first (see LedgerHistory).</summary>
    [ProtoMember(16)]
    public List<LedgerDay> LedgerDays { get; set; } = new();

    /// <summary>Code of the need the planner is working on, so plans don't flip back and forth.</summary>
    [ProtoMember(17)]
    public string PlanNeed { get; set; } = "";

    /// <summary>Last game day moods were worked out; 0 = not yet.</summary>
    [ProtoMember(18)]
    public int MoodDay { get; set; }

    /// <summary>Game day someone last died or left; lets jobs change early to fill the gap.</summary>
    [ProtoMember(19)]
    public double LastLossDay { get; set; }

    /// <summary>Code of the small project (a chest, a tool, seeds), kept apart from <see cref="PlanNeed"/>, the large one.</summary>
    [ProtoMember(20)]
    public string SmallPlanNeed { get; set; } = "";

    /// <summary>Whether a floor was waiting on earth when duties were last handed out. Not saved.</summary>
    public bool DutyEarth { get; set; }

    /// <summary>Game day duties were last handed out; 0 = never.</summary>
    [ProtoMember(21)]
    public int DutyDay { get; set; }

    /// <summary>Whether a need was an emergency when duties were handed out, so the town re-plans when one starts.</summary>
    [ProtoMember(22)]
    public bool DutyEmergency { get; set; }

    /// <summary>The planned layout: square, main road, civic site and lots; null until planned (see Core/Layout).</summary>
    [ProtoMember(23)]
    public LayoutData? Layout { get; set; }

    /// <summary>The building pile (chest and ground-stack cells); null until one is started.</summary>
    [ProtoMember(24)]
    public PileData? Pile { get; set; }

    /// <summary>The staked-out building; null when nothing is staked.</summary>
    [ProtoMember(25)]
    public BuildSiteData? Site { get; set; }

    /// <summary>Storage-area ground stacks that hold goods. Not saved; found again by looking.</summary>
    public List<BlockCoord> Stacks { get; set; } = new();

    /// <summary>Players who belong here, or have asked to (docs/STANDING.md section 4).</summary>
    [ProtoMember(117)]
    public List<Member> Members { get; set; } = new();

    /// <summary>Everywhere goods can be counted and taken from: the chests, then the storage-area stacks.</summary>
    /// <summary>Blocks a player picked to be filled with water (decision 433).</summary>
    [ProtoMember(31)]
    public List<BlockCoord> WaterSpots { get; set; } = new();

    /// <summary>What scouts and prospectors have come back and told of.</summary>
    [ProtoMember(32)]
    public List<TownFind> Finds { get; set; } = new();

    /// <summary>How many exploring trips have set out, so each goes somewhere new.</summary>
    [ProtoMember(33)]
    public int Trips { get; set; }

    /// <summary>Old dig pits made into stores, which are to have a cover over them (decision 449).</summary>
    [ProtoMember(34)]
    public List<PitStoreData> PitStores { get; set; } = new();

    /// <summary>Old dig pits made into fields. Kept even if the field area is taken away: it is still a hole (decision 490).</summary>
    [ProtoMember(35)]
    public List<PitStoreData> PitFields { get; set; } = new();

    /// <summary>Working camps made at sites scouts found (decision 495).</summary>
    [ProtoMember(36)]
    public List<CampData> Camps { get; set; } = new();

    /// <summary>Dangers explorers have seen (decision 498).</summary>
    [ProtoMember(37)]
    public List<TownFind> Threats { get; set; } = new();

    /// <summary>The town stakes nothing of its own before this day: a player took its stakes up (decision 502).</summary>
    [ProtoMember(38)]
    public double BuildHoldUntil { get; set; }

    /// <summary>When the next newcomer is due (decision 504); 0 = not worked out yet.</summary>
    [ProtoMember(39)]
    public double NextNewcomerDay { get; set; }

    /// <summary>Where the hunter's basket traps are set (decision 514).</summary>
    [ProtoMember(40)]
    public List<BlockCoord> Traps { get; set; } = new();

    /// <summary>The game day the traps were last rolled for, plus one (decision 571).</summary>
    [ProtoMember(50)]
    public int TrapRollDay { get; set; }

    /// <summary>The mine being worked, if any (decision 577).</summary>
    [ProtoMember(51)]
    public MineData? Mine { get; set; }

    /// <summary>Ore the town has finished with or given up on, and loose pieces already picked over (decision 577).</summary>
    [ProtoMember(52)]
    public List<BlockCoord> SpentOre { get; set; } = new();

    [ProtoMember(53)]
    public List<BlockCoord> PickedOver { get; set; } = new();

    /// <summary>The smith's firepit, the mould set down by it, and the charcoal pit with the day it was lit (decision 578).</summary>
    [ProtoMember(54)]
    public BlockCoord? Forge { get; set; }

    [ProtoMember(55)]
    public BlockCoord? Mould { get; set; }

    [ProtoMember(56)]
    public BlockCoord? CharPit { get; set; }

    [ProtoMember(57)]
    public double CharLitDay { get; set; }

    /// <summary>The square has been levelled for the chests to stand on (decision 581).</summary>
    [ProtoMember(58)]
    public bool SquareLevelled { get; set; }

    /// <summary>The copper veins the town has traced, and how much of each it has taken.</summary>
    [ProtoMember(59)]
    public List<VeinData> Veins { get; set; } = new();

    [ProtoMember(60)]
    public List<QuarryData> Quarries { get; set; } = new();

    [ProtoMember(61)]
    public List<SpoilYard> Yards { get; set; } = new();

    /// <summary>Crates standing in the yards, each for one kind of block.</summary>
    [ProtoMember(63)]
    public List<BlockCoord> Crates { get; set; } = new();

    /// <summary>The smith's anvil, once set down (decision 597).</summary>
    [ProtoMember(64)]
    public BlockCoord? Anvil { get; set; }

    /// <summary>The clay deposits the town has traced, and how much of each it has taken: the same share as of ore (decision 602).</summary>
    [ProtoMember(65)]
    public List<VeinData> ClayBeds { get; set; } = new();

    /// <summary>The tanning barrels set up, by what each is for (decision 603).</summary>
    [ProtoMember(66)]
    public Dictionary<int, BarrelSpot> Barrels { get; set; } = new();

    /// <summary>A new town has its one look over the land far round still to finish (decision 607).</summary>
    [ProtoMember(67)]
    public bool FarSurveyOwed { get; set; }

    /// <summary>How many columns of that look are done.</summary>
    [ProtoMember(68)]
    public int FarSurveyNext { get; set; }

    /// <summary>Old dig pits now flooded for cattails (decision 518).</summary>
    [ProtoMember(41)]
    public List<PitStoreData> PitReeds { get; set; } = new();

    /// <summary>The potter's pit kiln holes (decision 521).</summary>
    [ProtoMember(42)]
    public List<BlockCoord> Kilns { get; set; } = new();

    /// <summary>A new town is still to be given its first chest and seeds (decisions 526 and 529).</summary>
    [ProtoMember(43)]
    public bool FoundingOwed { get; set; }

    /// <summary>A new town is still to be given its quern (decision 555).</summary>
    [ProtoMember(46)]
    public bool QuernOwed { get; set; }

    /// <summary>A new town is still to have its longhouse put up (decision 619).</summary>
    [ProtoMember(73)]
    public bool LonghouseOwed { get; set; }

    /// <summary>The animal pen and what is in it (decision 623).</summary>
    [ProtoMember(74)]
    public PenData? Pen { get; set; }
    [ProtoMember(75)]
    public List<HerdAnimal> Herd { get; set; } = new();
    /// <summary>The last day the pen was seen to, and the last day each kind had young.</summary>
    [ProtoMember(76)]
    public int PenDay { get; set; }
    [ProtoMember(77)]
    public Dictionary<string, double> Births { get; set; } = new();

    /// <summary>Where the market stall stands, and the rusty gears the town has for trading (null: not traded yet) (decision 624).</summary>
    [ProtoMember(78)]
    public BlockCoord? Stall { get; set; }
    [ProtoMember(79)]
    public int? Purse { get; set; }
    /// <summary>Where the notice board stands (decision 741).</summary>
    [ProtoMember(112)]
    public BlockCoord? Board { get; set; }
    /// <summary>What each player has done today that counts towards a daily limit, by player, kind and day.</summary>
    [ProtoMember(113)]
    public Dictionary<string, double> DayTallies { get; set; } = new();
    /// <summary>Things taken or broken that can still be put right (decision 736).</summary>
    [ProtoMember(114)]
    public List<Wrong> Wrongs { get; set; } = new();
    /// <summary>Players who killed someone here, and until what day no good turn lifts them past Wary.</summary>
    [ProtoMember(115)]
    public Dictionary<string, double> Mourning { get; set; } = new();
    /// <summary>Blocks players put down inside town buildings, which are theirs to take up again.</summary>
    [ProtoMember(116)]
    public List<BlockCoord> PlayerBlocks { get; set; } = new();

    /// <summary>The hatches of the small cellars under houses and work buildings, dug or being dug (decision 627).</summary>
    [ProtoMember(80)]
    public List<BlockCoord> HomeCellars { get; set; } = new();

    /// <summary>The great cellar under the square has been chosen and is dug or being dug (decision 627).</summary>
    [ProtoMember(81)]
    public bool GreatCellar { get; set; }

    /// <summary>The outcast camp far off from this town, if it has one, and whether that has been settled yet (decision 629).</summary>
    [ProtoMember(82)]
    public OutcastCampData? Outcasts { get; set; }
    [ProtoMember(83)]
    public bool OutcastsRolled { get; set; }

    /// <summary>Raised plots on rock that soil is carried to (decision 633): FloorY is the ground, RimY the soil's top layer.</summary>
    [ProtoMember(84)]
    public List<PitStoreData> SoilPlots { get; set; } = new();

    /// <summary>Tool racks in the storage shed (decision 635).</summary>
    [ProtoMember(85)]
    public List<BlockCoord> Racks { get; set; } = new();

    /// <summary>The water of the well in the square, once it is up (decision 638).</summary>
    [ProtoMember(86)]
    public BlockCoord? Well { get; set; }

    /// <summary>The day the town last saw whether anyone paired up, plus one.</summary>
    [ProtoMember(87)]
    public int CoupleDayPlusOne { get; set; }

    /// <summary>The day the town last saw whether a child was born, plus one.</summary>
    [ProtoMember(88)]
    public int BirthDayPlusOne { get; set; }

    /// <summary>Blocks the town has dug from each digging area it planned, by the area's low corner (decision 647).</summary>
    [ProtoMember(89)]
    public Dictionary<string, int> PitDigs { get; set; } = new();

    /// <summary>Falls counted by ledge; -1 once the town has dealt with one (decision 649).</summary>
    [ProtoMember(90)]
    public Dictionary<string, int> Falls { get; set; } = new();

    /// <summary>Wells at road junctions, beside the one in the square (decision 652).</summary>
    [ProtoMember(91)]
    public List<BlockCoord> JunctionWells { get; set; } = new();

    /// <summary>The day the last pie went in the oven.</summary>
    [ProtoMember(92)]
    public int PieDay { get; set; }

    /// <summary>How built the town is still to be made, as a new world gave it (decision 657); 0 once done or never wanted.</summary>
    [ProtoMember(93)]
    public int BuildUp { get; set; }

    /// <summary>The other towns it knows of.</summary>
    /// <summary>The cooking fire that has a cover over it (decision 659), and which way its beam lies.</summary>
    /// <summary>Set while the town is asleep with no player near (decision 663).</summary>
    /// <summary>The town's dead, for the graveyard (decision 700).</summary>
    [ProtoMember(98)]
    public List<GraveData> Graves { get; set; } = new();

    /// <summary>The day the last of the town left or died; 0 while anyone lives there.</summary>
    [ProtoMember(99)]
    public int Fallen { get; set; }

    /// <summary>Those who left with no other town to go to, and are out in the camps (decision 687).</summary>
    [ProtoMember(100)]
    public List<string> Camped { get; set; } = new();

    /// <summary>Where the dead are buried, once anyone has been.</summary>
    [ProtoMember(101)]
    public RectData? Graveyard { get; set; }

    /// <summary>How worn a ruin has been made so far.</summary>
    [ProtoMember(102)]
    public int RuinStage { get; set; }

    /// <summary>The day settlers may move into a ruin: 0 not yet judged, less than 0 never.</summary>
    [ProtoMember(103)]
    public int ResettleDay { get; set; }

    /// <summary>What each player who has found the town saw of it last.</summary>
    [ProtoMember(104)]
    public List<SightData> Seen { get; set; } = new();

    [ProtoMember(105)]
    public string LeaderId { get; set; } = "";

    /// <summary>The year the leader was voted in for, plus one; 0 before any vote.</summary>
    [ProtoMember(106)]
    public int LeaderYear { get; set; }

    [ProtoMember(107)]
    public List<BookData> Books { get; set; } = new();

    /// <summary>Where the town's bookshelf stands.</summary>
    [ProtoMember(108)]
    public BlockCoord? Bookshelf { get; set; }

    /// <summary>A town made out in the world that nobody has come near: no time passes for it (decision 677).</summary>
    [ProtoMember(109)]
    public bool Unseen { get; set; }

    /// <summary>How many years the town had before it was found, and the day it fell in them if it did not last (0 if it stands).</summary>
    [ProtoMember(110)]
    public int PastYears { get; set; }

    [ProtoMember(111)]
    public int PastFall { get; set; }

    /// <summary>
    /// Every building that stands: those built, and the latest one once its stakes are up, which is still the current site until
    /// another is begun.
    /// </summary>
    public System.Collections.Generic.List<BuildSiteData> Standing()
    {
        var all = new System.Collections.Generic.List<BuildSiteData>(Built);
        if (Site is { Level: not 0 } site && site.Stakes.Count == 0) all.Add(site);
        return all;
    }

    [ProtoMember(97)]
    public Sleep.SleepState? Sleep { get; set; }

    [ProtoMember(95)]
    public BlockCoord? FireShelter { get; set; }

    [ProtoMember(96)]
    public bool FireShelterAlongX { get; set; }

    [ProtoMember(94)]
    public List<NeighbourData> Neighbours { get; set; } = new();

    /// <summary>Every well the town has, the square's first.</summary>
    public System.Collections.Generic.IEnumerable<BlockCoord> Wells() => Well is { } square
        ? System.Linq.Enumerable.Prepend(JunctionWells, square) : JunctionWells;

    /// <summary>Where the town's quern stands.</summary>
    [ProtoMember(47)]
    public BlockCoord? Quern { get; set; }

    /// <summary>Where the town keeps its bees: the middle place of the row of skeps.</summary>
    [ProtoMember(69)]
    public BlockCoord? Apiary { get; set; }

    /// <summary>A colony taken from a wild hive and not yet set down: what the skep it is in is made of.</summary>
    [ProtoMember(70)]
    public string? Colony { get; set; }

    /// <summary>The pot on the fire is for the crocks, and the last day one was put up (decision 595).</summary>
    [ProtoMember(71)]
    public bool PotForCrocks { get; set; }

    [ProtoMember(72)]
    public int PutUpDay { get; set; }

    /// <summary>The town's cooking fire.</summary>
    [ProtoMember(48)]
    public BlockCoord? Firepit { get; set; }

    /// <summary>The town's clay oven, once a potter has built it.</summary>
    [ProtoMember(49)]
    public BlockCoord? Oven { get; set; }

    /// <summary>What is known to lie round the town (decision 539).</summary>
    [ProtoMember(44)]
    public List<SupplyNote> Supplies { get; set; } = new();

    /// <summary>The chunk columns looked over for it, and on which day.</summary>
    [ProtoMember(45)]
    public Dictionary<long, double> Surveyed { get; set; } = new();

    /// <summary>Where people are bound for supplies, so that land is loaded until they have been. Not saved.</summary>
    public Dictionary<string, (int x, int z, long untilMs)> Heading { get; } = new();

    public IEnumerable<BlockCoord> Holdings => System.Linq.Enumerable.Concat(System.Linq.Enumerable.Concat(System.Linq.Enumerable.Concat(Storage, Stacks), Crates), Racks);

    /// <summary>Buildings already put up, kept when the next one is staked out.</summary>
    [ProtoMember(27)]
    public List<BuildSiteData> Built { get; set; } = new();

    /// <summary>The town cellar's hatch (see Core/Building/Cellar); null until one is staked (decision 427).</summary>
    [ProtoMember(28)]
    public BlockCoord? Cellar { get; set; }

    /// <summary>A townsperson has the hay off the cellar hatch; it is to be put back.</summary>
    [ProtoMember(29)]
    public bool CellarOpen { get; set; }

    /// <summary>A corner of each planned area a player took away: nothing is planned over those places again.</summary>
    [ProtoMember(30)]
    public List<BlockCoord> Refused { get; set; } = new();

    /// <summary>How far out the town is looking for supplies just now, in blocks. Not saved.</summary>
    public int SupplyReach { get; set; } = Bootstrap.Ring;

    /// <summary>Days of food at the last count. Not saved; read by work tasks to see if people rally.</summary>
    public double FoodDaysNow { get; set; } = double.MaxValue;

    /// <summary>Food under this many days is an emergency: everyone works (docs/MORALE.md, safeguards).</summary>
    public const double RallyBelowFoodDays = 5;

    public bool Rallying => FoodDaysNow < RallyBelowFoodDays;

    /// <summary>How many people the town has to feed: everyone but those on trial (decision 569).</summary>
    public int Mouths => Npcs.FindAll(n => !n.OnTrial && n.Guest == "").Count + (Npcs.FindAll(n => n.Guest != "").Count + 1) / 2;   // guests ration
}

/// <summary>One of a town's dead.</summary>
[ProtoContract]
public class GraveData
{
    [ProtoMember(1)] public string Name { get; set; } = "";
    [ProtoMember(2)] public int Day { get; set; }
    [ProtoMember(3)] public string Cause { get; set; } = "";
    /// <summary>A sign stands for them in the graveyard.</summary>
    [ProtoMember(4)] public bool Marked { get; set; }
}

/// <summary>A town as a player last saw it.</summary>
[ProtoContract]
public class SightData
{
    [ProtoMember(1)] public string Player { get; set; } = "";
    [ProtoMember(2)] public int Day { get; set; }
    [ProtoMember(3)] public int People { get; set; }
    [ProtoMember(4)] public bool Fallen { get; set; }
    [ProtoMember(5)] public bool Short { get; set; }
}

[ProtoContract]
public class CamperData
{
    [ProtoMember(1)] public string Id { get; set; } = "";
    [ProtoMember(2)] public string Name { get; set; } = "";
    [ProtoMember(3)] public string Gender { get; set; } = "male";
    [ProtoMember(4)] public bool Child { get; set; }
    [ProtoMember(5)] public bool Rough { get; set; }
    /// <summary>Has been given a body in the world.</summary>
    [ProtoMember(6)] public bool Bodied { get; set; }
    /// <summary>One of the outcasts who were there from the start, from no town.</summary>
    [ProtoMember(7)] public bool Outsider { get; set; }
    /// <summary>The person as they were, to be that person again in a town.</summary>
    [ProtoMember(8)] public NpcData? Person { get; set; }
}

/// <summary>A book on a town's shelf.</summary>
[ProtoContract]
public class BookData
{
    [ProtoMember(1)] public string Kind { get; set; } = "";
    [ProtoMember(2)] public string Title { get; set; } = "";
    [ProtoMember(3)] public string Author { get; set; } = "";
    [ProtoMember(4)] public string Text { get; set; } = "";
    [ProtoMember(5)] public int Year { get; set; }
    /// <summary>Players who have been given a copy.</summary>
    [ProtoMember(6)] public List<string> Copied { get; set; } = new();
}

/// <summary>What was in a town's stores on one day.</summary>
/// <summary>Where a town heaps what it digs (decision 593): the corner of the yard and the ground it lies on.</summary>
[ProtoContract]
public class SpoilYard
{
    [ProtoMember(1)] public int MinX { get; set; }
    [ProtoMember(2)] public int MinZ { get; set; }
    [ProtoMember(3)] public int Y { get; set; }
}

[ProtoContract]
public class QuarryData
{
    [ProtoMember(1)] public int MinX { get; set; }
    [ProtoMember(2)] public int MinZ { get; set; }
    [ProtoMember(3)] public int Size { get; set; }
    /// <summary>The ground block at the head of its stair.</summary>
    [ProtoMember(4)] public int Top { get; set; }
    [ProtoMember(5)] public int Depth { get; set; }
    /// <summary>Dug as far as it goes. Its ground stays spoken for.</summary>
    [ProtoMember(6)] public bool Done { get; set; }

    public int MaxX => MinX + Size - 1;
    public int MaxZ => MinZ + Size - 1;
}

/// <summary>Where one tanning barrel stands. A class of its own, as the saving cannot take a bare place as a list's value.</summary>
[ProtoContract]
public class BarrelSpot
{
    [ProtoMember(1)] public BlockCoord At { get; set; }
}

[ProtoContract]
public class VeinData
{
    /// <summary>The ore blocks as they stood when the vein was traced.</summary>
    [ProtoMember(1)] public List<BlockCoord> Cells { get; set; } = new();
    /// <summary>The ones the town has dug out.</summary>
    [ProtoMember(2)] public List<BlockCoord> Taken { get; set; } = new();

    /// <summary>How many more blocks of this vein are the town's to take. A vein too small for one is left whole.</summary>
    public int Left => System.Math.Max(0, Cells.Count / Mining.OneIn - Taken.Count);
}

[ProtoContract]
public class MineData
{
    [ProtoMember(1)] public BlockCoord Entry { get; set; }
    [ProtoMember(2)] public int Dx { get; set; }
    [ProtoMember(3)] public int Dz { get; set; }
    [ProtoMember(4)] public int Depth { get; set; }
    [ProtoMember(5)] public int Run { get; set; }
    [ProtoMember(6)] public BlockCoord Ore { get; set; }
    /// <summary>Standing places of the side tunnels, in the order they are driven.</summary>
    [ProtoMember(7)] public List<BlockCoord> Side { get; set; } = new();
    /// <summary>Where ore was taken from beside the tunnels, so those gaps are not taken for a cave.</summary>
    [ProtoMember(8)] public List<BlockCoord> Taken { get; set; } = new();
    /// <summary>A ladder shaft, for ore too deep for a straight cutting.</summary>
    [ProtoMember(9)] public bool Shaft { get; set; }
    /// <summary>Tunnels driven that lead nowhere in particular.</summary>
    [ProtoMember(10)] public int DeadEnds { get; set; }
    /// <summary>The standing places among the side tunnels that belong to those.</summary>
    [ProtoMember(11)] public List<BlockCoord> Wandered { get; set; } = new();
}

[ProtoContract]
public class TownFind
{
    [ProtoMember(1)] public string Kind { get; set; } = "";
    [ProtoMember(2)] public BlockCoord Pos { get; set; }
    [ProtoMember(3)] public int Count { get; set; }
    [ProtoMember(4)] public double Day { get; set; }
    /// <summary>For an ore trace: a prospector has been and looked (decision 451).</summary>
    [ProtoMember(5)] public bool Checked { get; set; }
    /// <summary>For a reading: the rock under the soil there.</summary>
    [ProtoMember(6)] public string Rock { get; set; } = "";
}

[ProtoContract]
public class LedgerDay
{
    [ProtoMember(1)] public int Day { get; set; }
    [ProtoMember(2)] public Dictionary<string, double> Amounts { get; set; } = new();
}

/// <summary>One line of a town's history.</summary>
[ProtoContract]
public class HistoryEntry
{
    [ProtoMember(1)] public double TotalDays { get; set; }
    [ProtoMember(2)] public string Text { get; set; } = "";

    /// <summary>Never dropped to make room: the founding, and deaths.</summary>
    [ProtoMember(3)] public bool Lasting { get; set; }
}

/// <summary>A placed work-area marker: one corner of an area for a job ("forestry", ...).</summary>
[ProtoContract]
public class WorkMarker
{
    [ProtoMember(1)] public string Job { get; set; } = "";
    [ProtoMember(2)] public BlockCoord Pos { get; set; }
    /// <summary>For a storage area's corners: what it holds (see StorageAreas); "" until picked.</summary>
    [ProtoMember(3)] public string Goods { get; set; } = "";
    /// <summary>0 for a marker block. Above 0 for a corner set with the surveyor's stick: the two corners with the same number are one area.</summary>
    [ProtoMember(4)] public int Area { get; set; }
    /// <summary>True for an area the town picked for itself (decision 428); the player's own do not count towards its quota.</summary>
    [ProtoMember(5)] public bool Planned { get; set; }
}

[ProtoContract]
public struct BlockCoord
{
    [ProtoMember(1)] public int X { get; set; }
    [ProtoMember(2)] public int Y { get; set; }
    [ProtoMember(3)] public int Z { get; set; }

    public BlockCoord(int x, int y, int z) { X = x; Y = y; Z = z; }

    public double DistanceSq(double x, double y, double z)
    {
        double dx = X + 0.5 - x, dy = Y - y, dz = Z + 0.5 - z;
        return dx * dx + dy * dy + dz * dz;
    }

    /// <summary>
    /// The in-game map counts east and south from the world's spawn point, not from the world's corner. Text meant for
    /// people shows places that way (set once at start); saved data and keys keep the real coordinates.
    /// </summary>
    public static int MapOffsetX, MapOffsetZ;

    public override string ToString() => $"{X - MapOffsetX}, {Y}, {Z - MapOffsetZ}";
}

/// <summary>An outcast camp: where it is, and whether it has been set up on the ground.</summary>
[ProtoContract]
public class OutcastCampData
{
    [ProtoMember(1)] public int X { get; set; }
    [ProtoMember(2)] public int Y { get; set; }
    [ProtoMember(3)] public int Z { get; set; }
    [ProtoMember(4)] public bool Built { get; set; }
    /// <summary>Those who left the town for want of food and had no other to go to.</summary>
    [ProtoMember(5)] public System.Collections.Generic.List<CamperData> People { get; set; } = new();
    /// <summary>Food the camp has, in pieces by item code.</summary>
    [ProtoMember(6)] public System.Collections.Generic.Dictionary<string, int> Stores { get; set; } = new();
    /// <summary>How much of each was last seen in the storage vessel.</summary>
    [ProtoMember(7)] public System.Collections.Generic.Dictionary<string, int> Shown { get; set; } = new();
    [ProtoMember(8)] public BlockCoord? Vessel { get; set; }
    [ProtoMember(9)] public System.Collections.Generic.List<BlockCoord> Plots { get; set; } = new();
    /// <summary>The last day lived through, and how many have been.</summary>
    [ProtoMember(10)] public int Day { get; set; }
    [ProtoMember(11)] public int Lived { get; set; }
}

/// <summary>The town's animal pen (decision 623): its sides, the height its animals stand on, and whether it lies in an old pit.</summary>
[ProtoContract]
public class PenData
{
    [ProtoMember(1)] public int MinX { get; set; }
    [ProtoMember(2)] public int MinZ { get; set; }
    [ProtoMember(3)] public int MaxX { get; set; }
    [ProtoMember(4)] public int MaxZ { get; set; }
    [ProtoMember(5)] public int FloorY { get; set; }
    [ProtoMember(6)] public bool InPit { get; set; }
}

/// <summary>One animal of the town's herd.</summary>
[ProtoContract]
public class HerdAnimal
{
    [ProtoMember(1)] public string Kind { get; set; } = "";
    [ProtoMember(2)] public bool Female { get; set; }
    /// <summary>The day it was born; a grown one brought in is given a day long past.</summary>
    [ProtoMember(3)] public double Born { get; set; }
    [ProtoMember(4)] public long EntityId { get; set; }
}

/// <summary>A pit used as a store: its sides, and the height of the cover (level with the ground round it).</summary>
[ProtoContract]
public class PitStoreData
{
    [ProtoMember(1)] public int MinX { get; set; }
    [ProtoMember(2)] public int MinZ { get; set; }
    [ProtoMember(3)] public int MaxX { get; set; }
    [ProtoMember(4)] public int MaxZ { get; set; }
    [ProtoMember(5)] public int RimY { get; set; }
    [ProtoMember(6)] public int FloorY { get; set; }
    /// <summary>Not in use, so it is to have a dirt lid (decision 510); since when it has stood idle (0 = in use).</summary>
    [ProtoMember(7)] public bool Capped { get; set; }
    [ProtoMember(8)] public double IdleSince { get; set; }
    /// <summary>Some of the lid has been laid, so there is dirt to dig off when it is wanted again.</summary>
    [ProtoMember(9)] public bool Lidded { get; set; }
}

[ProtoContract]
public class NeighbourData
{
    [ProtoMember(1)] public string Name { get; set; } = "";
    [ProtoMember(2)] public BlockCoord At { get; set; }
}
