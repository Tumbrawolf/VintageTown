using System;

namespace VintageTowns.Core.Planning;

/// <summary>
/// How much of each kind of food the town wants in store (decision 388). Food that spoils quickly is only worth keeping
/// for as long as it can be eaten fresh; food that keeps can be stored for the whole season ahead.
/// </summary>
public static class FoodTargets
{
    /// <summary>Spoiling food is stocked for this share of its fresh life, since half of it will be eaten and half lost on the way.</summary>
    public const double FreshShare = 0.5;

    /// <summary>The least any food is stocked for, however fast it spoils: a day's worth, so a meal is always at hand.</summary>
    public const double MinDays = 1;

    /// <summary>At or above this many fresh days, food counts as keeping well.</summary>
    public const double KeepsWellDays = 20;

    /// <summary>At or above this many fresh days, food counts as keeping a while.</summary>
    public const double KeepsAWhileDays = 6;

    /// <summary>How many days of the town's food need to stock of one item. <paramref name="freshDays"/> is 0 or less for food that does not spoil.</summary>
    public static double TargetDays(double freshDays, double wantedDays)
    {
        if (freshDays <= 0) return wantedDays;
        return Math.Clamp(freshDays * FreshShare, MinDays, wantedDays);
    }

    /// <summary>Satiety to stock of one item: its days times what the town eats in a day.</summary>
    public static double TargetSatiety(double freshDays, double wantedDays, int people, double satietyPerDay) =>
        TargetDays(freshDays, wantedDays) * Math.Max(1, people) * satietyPerDay;

    /// <summary>Where it ranks when picking what to gather: 0 keeps well (or never spoils), 1 keeps a while, 2 spoils fast.</summary>
    public static int Tier(double freshDays) => freshDays <= 0 || freshDays >= KeepsWellDays ? 0 : freshDays >= KeepsAWhileDays ? 1 : 2;

    public static bool Wanted(double storedSatiety, double freshDays, double wantedDays, int people, double satietyPerDay) =>
        storedSatiety < TargetSatiety(freshDays, wantedDays, people, satietyPerDay);
}
