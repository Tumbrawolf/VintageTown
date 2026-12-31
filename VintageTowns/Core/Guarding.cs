using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>The town's guards (decisions 112, 199 and 608). Pure rules.</summary>
public static class Guarding
{
    /// <summary>Full-time guards start at about this many people: one, then one more for every <see cref="OneMoreEvery"/>.</summary>
    public const int GuardTown = 8, OneMoreEvery = 6;

    /// <summary>Intruders are met this far past the edge of the planned town; marked dangers are gone after out to <see cref="OutRange"/>.</summary>
    public const int PastEdge = 32, OutRange = 128;

    /// <summary>A marked danger is only set out after between these hours, to be home by dark.</summary>
    public const double FromHour = 6, ToHour = 15;

    public static int Wanted(int people) => people < GuardTown ? 0 : 1 + (people - GuardTown) / OneMoreEvery;

    /// <summary>How much of a fight one of these is: a bear or a moose is as much as two wolves.</summary>
    public static int Strength(string danger) => danger is "bear" or "moose" ? 2 : 1;

    /// <summary>One guard takes on a lone creature, two together take three, each more two more (decision 199).</summary>
    public static bool CanTake(int guards, int against) => guards > 0 && against <= 2 * guards - 1;

    /// <summary>Who stays up tonight: with two or more guards they take it in turn; a lone guard sleeps, and wakes to an alarm.</summary>
    public static string? OnWatch(IEnumerable<string> guards, int night)
    {
        var all = guards.OrderBy(id => id, StringComparer.Ordinal).ToList();
        return all.Count < 2 ? null : all[Math.Abs(night) % all.Count];
    }

    /// <summary>The night an hour belongs to: from one dawn to the next.</summary>
    public static int Night(double totalDays) => (int)Math.Floor(totalDays - 0.25);

    /// <summary>The marked danger nearest the town that this many guards can deal with, leaving out any given up on for now.</summary>
    public static TownFind? Danger(TownData town, double today, int guards, Func<TownFind, bool> skip)
    {
        double Away(TownFind f) => Math.Sqrt(Math.Pow(f.Pos.X - town.Center.X, 2) + Math.Pow(f.Pos.Z - town.Center.Z, 2));
        return town.Threats.Where(t => today - t.Day <= Threats.ForgetDays && !skip(t) && Away(t) <= OutRange
                && CanTake(guards, Strength(t.Kind) * Math.Max(1, t.Count)))
            .OrderBy(Away).FirstOrDefault();
    }
}
