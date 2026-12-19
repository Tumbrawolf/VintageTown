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

    /// <summary>Days of food left untouched when a town eats from its stores for time no player was near.</summary>
    public double DaysOfFoodKeptWhileAway { get; set; } = 3;

    /// <summary>
    /// The planner hands out main jobs, and moods affect work speed and who skips a day (docs/PLANNER.md
    /// section 10 step 4, docs/MORALE.md step 1). Off by default until it's been seen working in game;
    /// with it off nothing changes and /vt npc job is the only way to give a job.
    /// </summary>
    public bool PlannerAssignsJobs { get; set; } = false;

    /// <summary>Builders put up their own scaffolding (it costs nothing and is removed afterwards).</summary>
    public bool FreeScaffolding { get; set; } = true;
}
