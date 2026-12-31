using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>Working camps (decision 495): which sites suit which job, and when one is worth going to. Pure rules.</summary>
public static class Camps
{
    public const string OreSite = "ore";
    /// <summary>Hay blocks a shelter takes: two for the back wall, one over the sleeper.</summary>
    public const int ShelterHay = 3;
    /// <summary>A camp stay ends after this many days, load or no load.</summary>
    public const double StayDays = 2.5;
    /// <summary>A site with nothing left is left alone this long.</summary>
    public const int QuietDays = 6;
    /// <summary>The furthest a town sends anyone to camp.</summary>
    public const int Furthest = 500;

    /// <summary>The kind of site this job camps at; null for jobs that do not camp.</summary>
    public static string? SiteFor(string job) =>
        // A miner goes for loose ore too far to mine: which ore is settled when setting out (decision 611)
        job == Jobs.Miner ? OreSite
        : job == Jobs.Gatherer ? Exploration.ForageSite : job == Jobs.Woodcutter ? Exploration.TimberSite : job == Jobs.Digger ? Exploration.ClaySite : null;

    /// <summary>The nearest site of this kind in reach that is not resting; null when there is none.</summary>
    public static TownFind? Pick(IEnumerable<TownFind> finds, IEnumerable<CampData> camps, BlockCoord centre, string kind, double today)
    {
        double Away(BlockCoord p) => Math.Sqrt(Math.Pow(p.X - centre.X, 2) + Math.Pow(p.Z - centre.Z, 2));
        return finds.Where(f => f.Kind == kind && Away(f.Pos) <= Furthest
                && !camps.Any(c => c.Kind == kind && c.At.Equals(f.Pos) && c.QuietUntil > today))
            .OrderBy(f => Away(f.Pos)).FirstOrDefault();
    }
}
