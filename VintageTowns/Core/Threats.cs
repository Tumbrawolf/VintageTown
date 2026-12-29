using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>Dangers explorers meet (decision 498): marked where last seen, for hunters and guards to go after later. Pure rules.</summary>
public static class Threats
{
    /// <summary>How near a danger is noticed; a sighting this close to a marked one of its kind is the same danger.</summary>
    public const int Sight = 24, SameDanger = 48, Most = 60;
    /// <summary>A danger not seen for this many days is taken to have moved on.</summary>
    public const int ForgetDays = 12;

    private static readonly (string prefix, string name)[] Hostile =
    {
        ("wolf-", "wolf"), ("bear-", "bear"), ("hyena-", "hyena"), ("pig-wild-", "wild boar"), ("deer-moose-", "moose"),
        ("drifter-", "drifter"), ("shiver-", "shiver"), ("bowtorn-", "bowtorn"), ("locust-", "locust"),
    };

    /// <summary>What a creature is called when it is a danger, or null.</summary>
    public static string? NameOf(string path) =>
        path.StartsWith("locust-hacked") ? null : Hostile.FirstOrDefault(h => path.StartsWith(h.prefix)).name;

    /// <summary>Marks a sighting: a danger already known moves to where it was seen last. True when new.</summary>
    public static bool Mark(List<TownFind> known, TownFind seen, double today)
    {
        known.RemoveAll(k => today - k.Day > ForgetDays);
        var same = known.FirstOrDefault(k => k.Kind == seen.Kind && Math.Abs(k.Pos.X - seen.Pos.X) <= SameDanger && Math.Abs(k.Pos.Z - seen.Pos.Z) <= SameDanger);
        if (same != null)
        {
            if (seen.Day >= same.Day) { same.Pos = seen.Pos; same.Day = seen.Day; same.Count = Math.Max(same.Count, seen.Count); }
            return false;
        }
        known.Add(seen);
        if (known.Count > Most) known.RemoveAt(0);
        return true;
    }

    /// <summary>Where to step to: away from the danger, leaning to whichever side leads on toward the goal.</summary>
    public static (int x, int z) StepRound(int x, int z, int dangerX, int dangerZ, int goalX, int goalZ, int far = 20)
    {
        double ax = x - dangerX, az = z - dangerZ, length = Math.Sqrt(ax * ax + az * az);
        if (length < 0.5) { ax = 1; az = 0; length = 1; }
        ax /= length; az /= length;
        double side = -az * (goalX - x) + ax * (goalZ - z) >= 0 ? 1 : -1;
        double dx = ax - az * side, dz = az + ax * side, d = Math.Sqrt(dx * dx + dz * dz);
        return (x + (int)Math.Round(dx / d * far), z + (int)Math.Round(dz / d * far));
    }
}
