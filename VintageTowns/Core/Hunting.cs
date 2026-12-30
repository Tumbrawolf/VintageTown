using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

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

    /// <summary>Marked dangers two hunters go after together (decision 513). Bears and moose are too much for two with spears.</summary>
    private static readonly string[] PairDangers = { "wolf", "hyena", "wild boar" };
    public const int DangerRange = 128, PackTooBig = 3, Together = 12;

    public static bool PairCanTake(string? danger) => danger != null && PairDangers.Contains(danger);

    /// <summary>The nearest marked danger to the town that a pair can deal with, leaving out any given up on for now.</summary>
    public static TownFind? Danger(TownData town, double today, Func<TownFind, bool> skip) =>
        town.Threats.Where(t => PairCanTake(t.Kind) && today - t.Day <= Threats.ForgetDays && !skip(t))
            .Select(t => (t, d: Math.Sqrt(Math.Pow(t.Pos.X - town.Center.X, 2) + Math.Pow(t.Pos.Z - town.Center.Z, 2))))
            .Where(x => x.d <= DangerRange).OrderBy(x => x.d).Select(x => x.t).FirstOrDefault();

    /// <summary>
    /// The two who go: the town's hunters, and when there is only one, a gatherer, woodcutter or farmer to go along. Empty when
    /// the town is too small or two cannot be found. The first leads.
    /// </summary>
    public static List<NpcData> Party(TownData town, Func<NpcData, bool> fit)
    {
        var party = new List<NpcData>();
        if (town.Npcs.Count < Planning.Adviser.HunterTown) return party;
        party.AddRange(town.Npcs.Where(n => n.Job == Jobs.Hunter && fit(n)).OrderBy(n => n.Id, StringComparer.Ordinal).Take(2));
        if (party.Count == 0) return party;
        var helpers = new[] { Jobs.Gatherer, Jobs.Woodcutter, Jobs.Farmer };
        if (party.Count < 2)
            party.AddRange(town.Npcs.Where(n => !n.JobPinned && helpers.Contains(n.Job) && fit(n))
                .OrderBy(n => Array.IndexOf(helpers, n.Job)).ThenBy(n => n.Id, StringComparer.Ordinal).Take(1));
        if (party.Count < 2) party.Clear();
        return party;
    }

    public static double HitChance(double distance) =>
        distance <= 3 ? 0.9 : distance >= ThrowRange ? 0.45 : 0.9 - (distance - 3) / (ThrowRange - 3) * 0.45;
}
