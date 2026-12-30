using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>What a town's hunter takes and what it leaves (decision 512). Pure rules.</summary>
public static class Hunting
{
    /// <summary>Animals are hunted out to here from the town centre, and a pair of a kind is kept within this of each other.</summary>
    public const int Range = 96, PairRange = 64;
    /// <summary>With this many days of food in store the hunter does other work.</summary>
    public const double PlentyDays = 45;
    public const double FromHour = 6, ToHour = 17;
    public const double ThrowRange = 10;

    // Not wolves, bears, boar or moose: those are dangers, and one person is no match for them
    private static readonly string[] Prey = { "hare-", "chicken-", "deer-", "goat-", "sheep-bighorn-", "gazelle-" };

    public static bool IsPrey(string path) => Prey.Any(path.StartsWith) && !path.StartsWith("deer-moose-");

    public static bool IsYoung(string path) => path.Contains("baby") || path.Contains("poult");

    public static string Kind(string path) => path.Split('-')[0];

    public static string Sex(string path) =>
        path.Contains("-female") || path.EndsWith("-hen") ? "female" : path.Contains("-male") || path.EndsWith("-rooster") ? "male" : "";

    /// <summary>Only when a male and a female of the same kind are still about once this one is gone.</summary>
    public static bool LeavesAPair(IEnumerable<string> othersNearby) =>
        othersNearby.Select(Sex).Distinct().Count(s => s != "") >= 2;

    public static double HitChance(double distance) =>
        distance <= 3 ? 0.9 : distance >= ThrowRange ? 0.45 : 0.9 - (distance - 3) / (ThrowRange - 3) * 0.45;
}
