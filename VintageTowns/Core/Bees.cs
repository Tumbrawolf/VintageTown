namespace VintageTowns.Core;

/// <summary>A town's beekeeping (decision 613). Pure rules.</summary>
public static class Bees
{
    /// <summary>Skeps to an apiary. One full one is always left standing, to fill the others.</summary>
    public const int Skeps = 3;

    /// <summary>How far off a wild hive is still worth walking to.</summary>
    public const double Furthest = 300;

    /// <summary>
    /// Flowers the game wants about a full skep before it fills an empty one, with this many full skeps standing: more than three
    /// to a hive and three over.
    /// </summary>
    public static int FlowersFor(int full) => 3 * full + 4;

    /// <summary>Enough for the last place to be filled with the others full.</summary>
    public static readonly int FlowersWanted = FlowersFor(Skeps - 1);

    public enum Task { None, Harvest, SetColony, SetEmpty, PlantFlower, GoToWildHive }

    /// <summary>
    /// What to do next. Full, ripe, empty and bare are the apiary's places: with bees, ready to harvest, with an empty skep, and with
    /// none. A colony is bees on their way home from a wild hive.
    /// </summary>
    public static Task Next(int full, int ripe, int empty, int bare, bool colony, bool haveSkep, bool wildKnown, int flowers, bool flowersKnown)
    {
        // The last full skep is never harvested: it is what fills the others
        if (ripe > 0 && full > 1) return Task.Harvest;
        if (colony && empty + bare > 0) return Task.SetColony;
        // With no bees at all, the first skep is filled by hand at a wild hive; setting out empty ones would bring none
        if (full == 0 && !colony) return haveSkep && wildKnown ? Task.GoToWildHive : Task.None;
        if (flowers < FlowersWanted && flowersKnown) return Task.PlantFlower;
        return bare > 0 && haveSkep ? Task.SetEmpty : Task.None;
    }
}
