namespace VintageTowns.Core;

/// <summary>
/// Server settings, stored as ModConfig/vintagetowns.json in the game's data folder. A missing
/// setting gets its default here, so new settings appear without breaking old files.
/// </summary>
public class TownsConfig
{
    /// <summary>
    /// Towns fill under fields and building foundations with low-quality soil that doesn't come
    /// from storage. Not strictly realistic, but keeps towns from stalling on dirt hauling.
    /// </summary>
    public bool FreeFillDirt { get; set; } = true;

    /// <summary>The block used for free filling.</summary>
    public string FreeFillBlock { get; set; } = "game:soil-verylow-none";

    /// <summary>Food one townsperson eats in a day, in the game's satiety (a player holds 1500).</summary>
    public double SatietyPerDay { get; set; } = 500;

    /// <summary>How fast townspeople walk compared with the base speed in their definition (decision 396). 1 = as before.</summary>
    public double WalkSpeedFactor { get; set; } = 2.0;

    /// <summary>Each person walks a little faster or slower than the others, by up to this share either way (0 for everyone alike).</summary>
    public double WalkSpeedVariety { get; set; } = 0.15;

    /// <summary>How far from a town's centre, in blocks, a work marker may stand and still belong to it (decision 421).</summary>
    public int MarkerReach { get; set; } = 320;

    /// <summary>How far a town that is short of food, sticks or room looks for them, in blocks (decision 538). Once it isn't, it looks to
    /// 100 blocks past its own edge (decision 539).</summary>
    public int SupplyReach { get; set; } = 256;

    /// <summary>How far round it a newly founded town looks over the land, once, so it starts knowing where things are. 0 to turn off.</summary>
    public int FoundingSurvey { get; set; } = 500;

    /// <summary>Keep each town's land loaded and its people at work with no player near (decision 422).</summary>
    public bool KeepTownsLoaded { get; set; } = true;

    /// <summary>
    /// A town with no player within this many blocks falls asleep (decision 663): it is lived through day by day as sums, and the
    /// chests, fields and trees are made to match when someone comes near. 0 keeps every town awake.
    /// </summary>
    public int SleepDistance { get; set; } = 600;

    /// <summary>No more towns are made or resettled once this many have people in them.</summary>
    public int TownLimit { get; set; } = 300;

    /// <summary>How far, in blocks, someone leaving a starving town will walk to another.</summary>
    public int LeaverWalk { get; set; } = 3000;

    /// <summary>The share of townspeople who will never leave a town, however hungry it goes.</summary>
    public double StayerShare { get; set; } = 0.25;

    /// <summary>Towns scattered round a new world have already stood for some years, with people, graves and books to show for it.</summary>
    public bool SimulatedPasts { get; set; } = true;

    /// <summary>How likely a town with a past did not last, and is found as a ruin.</summary>
    public double RuinChance { get; set; } = 1.0 / 6;

    /// <summary>A planned town picks its own farm, digging and forestry areas (decision 428).</summary>
    public bool PlanWorkAreas { get; set; } = true;

    /// <summary>A planned town stakes its own buildings as it needs them (decision 502).</summary>
    public bool AutoBuild { get; set; } = true;

    /// <summary>About how many people a year come to a town with food and a free bed (decision 504); 0 = none.</summary>
    public double NewcomersPerYear { get; set; } = 1.5;

    /// <summary>The most stone path laid on a town square in one game day; it is a long job, not a rushed one (decision 424). 0 = none.</summary>
    public int SquareStonePerDay { get; set; } = 8;

    /// <summary>Extra tree seeds a woodcutter gets from each tree felled, so a town can plant its grove (decision 431). 0 = none.</summary>
    public int SeedsPerTree { get; set; } = 2;

    /// <summary>Days of food left untouched when a town eats from its stores for time no player was near.</summary>
    public double DaysOfFoodKeptWhileAway { get; set; } = 3;

    /// <summary>
    /// The planner hands out main jobs, and moods affect work speed and who skips a day (docs/PLANNER.md
    /// section 10 step 4, docs/MORALE.md step 1). On by default since it was seen working in game;
    /// with it off nothing changes and /vt npc job is the only way to give a job.
    /// </summary>
    public bool PlannerAssignsJobs { get; set; } = true;

    /// <summary>
    /// Townspeople walk with our own pathfinder (docs/PATHFINDER.md, decisions 313 and 323) instead of the game's. Off
    /// until it has passed the in-game test (TEST-CHECKLIST part 9); the test menu can switch it on for a session.
    /// </summary>
    public bool OwnPathfinder { get; set; } = true;

    /// <summary>People who come with a newly founded town.</summary>
    public int Founders { get; set; } = 5;

    /// <summary>A town with this many people takes in no more newcomers (and, later, has no more children); 0 = no limit.</summary>
    public int MaxTownPopulation { get; set; } = 0;

    /// <summary>A town puts a free well in its square (decision 638).</summary>
    public bool CentralWell { get; set; } = true;

    /// <summary>Further free wells go up where streets meet, once the road there is paved (decision 652).</summary>
    public bool JunctionWells { get; set; } = true;

    /// <summary>A new world starts with a town near spawn (decision 655).</summary>
    public bool SpawnTown { get; set; } = true;

    /// <summary>How many more towns a new world has, scattered round spawn, and about how far out.</summary>
    public int ScatteredTowns { get; set; } = 8;

    /// <summary>The fewest blocks between one town of a new world and another (decision 656).</summary>
    public int TownSpacing { get; set; } = 2500;

    /// <summary>Further from spawn, more scattered towns start partly or fully built (decision 657): the odds at their highest, 0 for none, and how far out that is.</summary>
    public double BuiltTownChance { get; set; } = 0.9;
    public int BuiltTownDistance { get; set; } = 8000;

    /// <summary>Camps of outcasts appear out in the world near new towns (decision 629).</summary>
    public bool OutcastCamps { get; set; } = true;

    /// <summary>Couples have children (docs/FAMILIES.md). Takes effect once families are built.</summary>
    public bool Families { get; set; } = true;

    /// <summary>The chance each game day that two single people in a town become a couple; 0 = never.</summary>
    public double CoupleChancePerDay { get; set; } = 0.15;

    /// <summary>The chance each game day that a couple who could have a child does; 0 = never.</summary>
    public double ChildChancePerDay { get; set; } = 0.15;

    /// <summary>How long a child takes to grow up, in game years. 0.25 (a season) while testing; 1 is the intended length.</summary>
    public double ChildGrowsUpInYears { get; set; } = 0.25;

    /// <summary>Builders put up their own scaffolding (it costs nothing and is removed afterwards).</summary>
    public bool FreeScaffolding { get; set; } = true;

    /// <summary>A town with no clay near home builds its cobblestone walls from stones alone.</summary>
    public bool FreeMortar { get; set; } = true;

    /// <summary>
    /// How far, in blocks, a new town looks for ground it can live on when the place asked for has nowhere to farm or dig.
    /// 0 founds it where asked regardless.
    /// </summary>
    public int FoundingSearch { get; set; } = 576;

    /// <summary>How fast players earn a town's trust: 1 as designed, 2 twice as fast, 0.5 half (decision 734).</summary>
    public double StandingSpeed { get; set; } = 1;

    /// <summary>How many players one town takes as members (decision 757).</summary>
    public int MembersPerTown { get; set; } = 4;

    /// <summary>How many towns one player may belong to (decision 270).</summary>
    public int TownsPerPlayer { get; set; } = 1;
}
