namespace VintageTowns.Core.Simulation;

/// <summary>
/// Every number the town simulation uses. DECIDED values come from docs/DESIGN.md; SPEC values are
/// proposals in docs/PLANNER.md; the rest are ASSUMED and should be replaced by measurements from
/// awake towns (see docs/SIMULATION.md).
/// </summary>
public record SimConfig
{
    // Calendar
    public int DaysPerYear { get; init; } = 108;
    public double WorkHours { get; init; } = 11;                // SPEC

    // People
    public int StartPeople { get; init; } = 5;                  // DECIDED (74)
    public double ChildYears { get; init; } = 2;                // DECIDED (77)
    /// <summary>Lifespan in years, rolled at birth between these two. DECIDED (104). Max 0 = nobody dies of age.</summary>
    public double LifeMin { get; init; } = 20;
    public double LifeMax { get; init; } = 100;
    /// <summary>1 = every lifespan equally likely; higher = more short lives. At 3, half die by 30 and about 1 in 5 pass 60.</summary>
    public double LifeSkew { get; init; } = 3;

    /// <summary>Lifespan for a roll from 0 to 1.</summary>
    public double LifeYears(double roll) => LifeMin + (LifeMax - LifeMin) * System.Math.Pow(roll, LifeSkew);
    public int MaxPeople { get; init; } = 25;                   // DECIDED (102)
    public bool Families { get; init; } = true;
    public double CoupleChancePerDay { get; init; } = 0.02;     // ASSUMED
    public double BirthChancePerDay { get; init; } = 0.02;      // ASSUMED, once conditions are met
    public int BirthGapDays { get; init; } = 54;                // ASSUMED
    public double NewcomersPerYear { get; init; } = 1.5;        // ASSUMED: arrivals who ask to stay
    public double DangerDeathsPerPersonYear { get; init; } = 0.03; // ASSUMED: wolves, drifters, storms
    public double FoodDaysForGrowth { get; init; } = 15;        // ASSUMED: "food is secure"

    // Food, in satiety
    public double NeedPerDay { get; init; } = 500;              // ASSUMED
    public double ChildNeed { get; init; } = 0.5;               // SPEC
    public double ForagePerHour { get; init; } = 260;           // ASSUMED, at full growth
    public double GrainPerPlot { get; init; } = 500;            // ASSUMED
    public double VegPerPlot { get; init; } = 750;              // ASSUMED
    public int GrowDays { get; init; } = 20;                    // ASSUMED
    public double PotBonus { get; init; } = 1.25;               // ASSUMED, grain only
    public double StartFoodDays { get; init; } = 15;            // ASSUMED (81 gives a chest of food)
    public int StartPlots { get; init; } = 25;                  // ASSUMED (81 gives a small field)
    /// <summary>How much harvests vary from year to year (standard deviation, ASSUMED).</summary>
    public double HarvestSwing { get; init; } = 0.18;
    public double SpoilForage { get; init; } = 0.06;            // per day, ASSUMED
    public double SpoilVeg { get; init; } = 0.012;
    public double SpoilGrain { get; init; } = 0.002;

    /// <summary>
    /// SPEC wants 10 days of food in spring and summer, rising through autumn to winter + 10.
    /// When true, the town instead looks ahead to the day the next harvest comes in.
    /// </summary>
    public bool LookAheadToHarvest { get; init; } = false;
    /// <summary>When food won't last to the next harvest, eat less early rather than nothing late.</summary>
    public bool Rationing { get; init; } = false;

    /// <summary>Only grow (births, newcomers) while the land could feed everyone once the children are adults.</summary>
    public bool KnowsItsLimit { get; init; } = false;
    /// <summary>Spare yearly food the town insists on before growing: 1.25 means a quarter more than it needs.</summary>
    public double LimitMargin { get; init; } = 1.25;
    /// <summary>Days between one household leaving and the next; 0 means all at once is possible.</summary>
    public int DaysBetweenLeaving { get; init; } = 0;
    /// <summary>Scales the land suitable for fields (ASSUMED 90 to 300 plots per town).</summary>
    public double LandScale { get; init; } = 1;

    // Hunger stages, in days short of food (SPEC, PLANNER.md section 5)
    public double SlowAt { get; init; } = 1;
    public double VerySlowAt { get; init; } = 3;
    public double LeaveAt { get; init; } = 7;
    public double StopAt { get; init; } = 14;
    public double DeathAt { get; init; } = 20;
    public double LeaveChancePerDay { get; init; } = 0.06;      // ASSUMED
    public double HungerRecovery { get; init; } = 0.75;         // stages recovered per well-fed day, ASSUMED

    // Work
    public double HelperSkill { get; init; } = 0.7;             // ASSUMED
    public double LogsPerHour { get; init; } = 5;               // ASSUMED, includes walking
    public double EarthPerHour { get; init; } = 22;             // ASSUMED
    public double GrassPerHour { get; init; } = 40;             // ASSUMED
    public double FirewoodPerLog { get; init; } = 4;
    public double ToolLifeHours { get; init; } = 70;            // ASSUMED, stone tools

    // Raids and storms (docs/DANGER.md, release 0.4). All ASSUMED.
    public bool Raids { get; init; } = false;
    /// <summary>Raids per year for a town of average wealth about 1,500 blocks from a camp.</summary>
    public double RaidsPerYear { get; init; } = 0.6;
    /// <summary>Camps raid whenever their own food runs low (DECIDED 115).</summary>
    public bool HungryCamps { get; init; } = true;
    public double CampHungryAt { get; init; } = 5;              // days of food left
    public double CampForage { get; init; } = 1.7;              // person-days found per person on a good day, ASSUMED
    public double CampStoreDays { get; init; } = 40;            // ASSUMED: camps keep little
    public int CampRaidGap { get; init; } = 12;                 // days between a camp's hungry raids
    public double CarryPerRaider { get; init; } = 12;           // person-days of food
    // Hunting (docs/ANIMALS.md). All ASSUMED.
    public bool Hunting { get; init; } = false;
    public double MeatPerHour { get; init; } = 170;             // satiety, with plenty of game about
    public double GameLand { get; init; } = 60000;              // satiety of meat living around a town
    public double GameRegrowth { get; init; } = 0.012;          // share of what's there, per day
    /// <summary>Hunters stop when game falls to this share; 0 = they never stop.</summary>
    public double LeaveGame { get; init; } = 0.5;

    // Morale (docs/MORALE.md, Core/Moods.cs). Off: the simpler rule used in earlier runs.
    public bool Moods { get; init; } = false;
    public bool Feasts { get; init; } = true;
    /// <summary>For tests: without it, unhappy people skip work even when food is short.</summary>
    public bool RallyInEmergency { get; init; } = true;

    // Cults and drifting traits (docs/DEPTH.md, release 0.9). All ASSUMED.
    public bool Character { get; init; } = false;
    public double CultStart { get; init; } = 0.03;              // towns that begin that way
    public double PreachersPerYear { get; init; } = 0.015;       // visits per town
    public double FearFades { get; init; } = 0.008;             // per day
    public double CultBreaksPerYear { get; init; } = 0.12;      // once the price shows
    public double Offerings { get; init; } = 0.08;              // of each harvest
    public double BlightPerYear { get; init; } = 0.05;          // harvest lost, adding up to 0.4
    /// <summary>How fast events move a trait, and how fast it drifts back to the town's nature.</summary>
    public double TraitPush { get; init; } = 1;
    public double TraitReturn { get; init; } = 0.0015;

    // War (docs/WAR.md, release 0.8). ASSUMED, tuned to about one war per 16 towns every 10 years (DECIDED 132).
    public bool Wars { get; init; } = false;
    public double TensionRate { get; init; } = 0.4;
    public double WarReach { get; init; } = 5000;
    public double YearlyTribute { get; init; } = 0.08;          // of an annexed town's food stores
    public bool AlliesHelp { get; init; } = true;

    // Leaders (docs/LEADERS.md, release 0.7). Types DECIDED (128); numbers ASSUMED.
    public bool Leaders { get; init; } = false;
    /// <summary>For tests: every leader is this type, or -1 for whoever the town picks.</summary>
    public int OnlyLeader { get; init; } = -1;
    public bool CanReplaceLeaders { get; init; } = true;
    /// <summary>Spare-food margin by type: plain, steward, glory seeker, defender, greedy.</summary>
    public double[] LeaderMargin { get; init; } = { 0.8, 1.15, 0.65, 0.9, 0.8 };
    public double GreedyTake { get; init; } = 0.12;             // of each harvest, gone for good

    // Knowledge and metal (docs/KNOWLEDGE.md, release 0.6). All ASSUMED except the pace.
    public bool Tech { get; init; } = false;
    /// <summary>Years of steady work for copper, bronze, iron, then steel and machines. DECIDED (122): about 3 to iron.</summary>
    public double[] StepYears { get; init; } = { 0.7, 1.0, 1.3, 3.0 };
    /// <summary>Fewest adults a town needs to spare the people each step takes.</summary>
    public int[] StepAdults { get; init; } = { 5, 6, 7, 10 };
    /// <summary>Chance a town has each within reach: copper, tin or another alloy metal, iron, good fuel.</summary>
    public double[] OreChance { get; init; } = { 0.45, 0.25, 0.4, 0.4 };
    public bool OreByTrade { get; init; } = true;
    public bool Apprentices { get; init; } = true;
    public bool Books { get; init; } = true;

    // Trade between towns (docs/TRADE.md, release 0.5). All ASSUMED.
    public bool Trade { get; init; } = false;
    /// <summary>Days between a town's regular runs of what it's known for (DECIDED 120); 0 = food trade only.</summary>
    public double GoodsRunDays { get; init; } = 0;
    public bool Ambushes { get; init; } = true;
    public bool CaravanGuards { get; init; } = true;            // after a first robbery
    public bool Carts { get; init; } = true;                    // once the road is formed (DECIDED 117)
    public double TradeReach { get; init; } = 7000;             // blocks
    public double BlocksPerDay { get; init; } = 2600;
    public double PackLoad { get; init; } = 30;                 // person-days of food per walker
    public double CartLoad { get; init; } = 250;
    public double RoadPerTrip { get; init; } = 0.06;            // wear, 0 to 1; carts from 0.5
    public int GuardsFrom { get; init; } = 8;                   // DECIDED (112)
    public double DownedDies { get; init; } = 0.3;              // badly hurt and not saved in time
    /// <summary>Chance a raid is out for people, not only goods (DECIDED 114): usually, and when raiders outnumber the town's able adults.</summary>
    public double BrutalChance { get; init; } = 0.1;
    public double BrutalWhenOutnumbered { get; init; } = 0.6;
    public double StormGapDays { get; init; } = 18;

    /// <summary>
    /// The balance found with tools/TownSim (docs/SIMULATION.md section 8): towns plan ahead and know
    /// their land, but are a little optimistic, and harvests vary, so some still fall.
    /// </summary>
    public static SimConfig Recommended => new()
    {
        LookAheadToHarvest = true, KnowsItsLimit = true, Rationing = true, DaysBetweenLeaving = 1,
        LimitMargin = 0.8, HarvestSwing = 0.36, LandScale = 3,
    };
}
