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
    public const double ThrowRange = 12, BowRange = 20;
    /// <summary>Wounded game is followed this far from the town, and given up only after this long without a hit.</summary>
    public const int ChaseRange = 340;
    public const long WoundedMs = 240_000;
    /// <summary>Traps the town keeps out, and how far from its centre they go.</summary>
    public const int Traps = 3, TrapNear = 24, TrapFar = 72;
    /// <summary>The odds, each game day, that a baited town trap is found holding a hare (decision 571).</summary>
    public const double TrapCatchChance = 0.5;

    /// <summary>
    /// With no game in sight they leave town for it (decision 572): the grounds they make for are this far out, they take
    /// nothing further than <see cref="Roam"/> from the centre, and they start back by <see cref="HomeHour"/>.
    /// </summary>
    public const int GroundNear = 128, GroundFar = 224, Roam = 320, FarFromHome = 80, HomeHour = 15;

    /// <summary>
    /// What a ground with nothing to take may still give (decision 573): one try a day, which comes off more often than not,
    /// and a stack of meat of about what an animal or two would give.
    /// </summary>
    public const double EmptyGroundChance = 0.6;
    public const int EmptyGroundLeast = 2, EmptyGroundMost = 8;

    /// <summary>The fat that comes with so much meat (decision 595).</summary>
    public static int FatWith(int meat) => meat <= 0 ? 0 : Math.Max(1, meat / 3);

    /// <summary>Raw meat found on an empty ground: none when today's try is used up or does not come off. Rolls are 0 to 1.</summary>
    public static int EmptyGroundMeat(NpcData npc, int day, double luck, double size)
    {
        if (npc.ForagedOnDayPlusOne == day + 1) return 0;
        npc.ForagedOnDayPlusOne = day + 1;
        if (luck >= EmptyGroundChance) return 0;
        return Math.Min(EmptyGroundMost, EmptyGroundLeast + (int)(size * (EmptyGroundMost - EmptyGroundLeast + 1)));
    }

    /// <summary>Where a hunter makes for: hunters start on different sides, and each empty ground turns them an eighth further round.</summary>
    public static (int x, int z) Ground(int centreX, int centreZ, int who, int hunters, int tried)
    {
        double angle = who * Math.PI * 2 / Math.Max(1, hunters) + tried * Math.PI / 4;
        int away = GroundNear + tried % 3 * (GroundFar - GroundNear) / 2;
        return (centreX + (int)Math.Round(Math.Sin(angle) * away), centreZ - (int)Math.Round(Math.Cos(angle) * away));
    }

    // Everything a hunter can bring down (decision 568). Not wolves, hyenas, boar, bears or moose: those are dangers, and one
    // person is no match for them
    private static readonly string[] Prey = { "hare-", "chicken-", "deer-", "goat-", "sheep-", "gazelle-", "raccoon-", "fox-" };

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

    /// <summary>Nearly sure close to, three in four at the far end of the weapon's range.</summary>
    public static double HitChance(double distance, double range) =>
        distance <= range / 3 ? 0.95 : distance >= range ? 0.75 : 0.95 - (distance - range / 3) / (range * 2 / 3) * 0.2;
}
