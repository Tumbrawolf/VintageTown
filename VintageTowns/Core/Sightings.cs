using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// The towns a player has found, each as it was when they last saw it (decision 703): news of what has happened since does not
/// travel yet.
/// </summary>
public static class Sightings
{
    /// <summary>How near a player must come for a town to count as seen.</summary>
    public const int Near = 200;

    public static void Note(TownData town, string player, int today)
    {
        var seen = town.Seen.FirstOrDefault(s => s.Player == player);
        if (seen == null) town.Seen.Add(seen = new SightData { Player = player });
        seen.Day = today;
        seen.People = town.Npcs.Count;
        seen.Fallen = town.Fallen != 0;
        seen.Short = town.Fallen == 0 && town.Rallying;
    }

    /// <summary>The way from one place to another, as on a compass: north is where Z falls.</summary>
    public static string Heading(int dx, int dz)
    {
        string[] points = { "east", "south-east", "south", "south-west", "west", "north-west", "north", "north-east" };
        return points[((int)Math.Round(Math.Atan2(dz, dx) / (Math.PI / 4)) + 8) % 8];
    }

    /// <summary>The list for a player standing at x, z, nearest first.</summary>
    public static string List(IEnumerable<TownData> towns, string player, int x, int z, int today)
    {
        var found = towns.Select(t => (town: t, seen: t.Seen.FirstOrDefault(s => s.Player == player))).Where(p => p.seen != null)
            .Select(p => (p.town, p.seen, away: Math.Sqrt(Math.Pow(p.town.Center.X - x, 2) + Math.Pow(p.town.Center.Z - z, 2))))
            .OrderBy(p => p.away).ToList();
        if (found.Count == 0) return "You have not found any towns yet.";
        return string.Join("\n", found.Select(p =>
        {
            string where = p.away < Near ? "here" : $"{(int)Math.Round(p.away / 10) * 10} blocks {Heading(p.town.Center.X - x, p.town.Center.Z - z)}";
            int ago = Math.Max(0, today - p.seen!.Day);
            string when = ago == 0 ? "today" : ago == 1 ? "yesterday" : $"{ago} days ago";
            string how = p.seen.Fallen ? "a ruin, nobody living there"
                : $"{p.seen.People} {(p.seen.People == 1 ? "person" : "people")}{(p.seen.Short ? ", short of food" : "")}";
            return $"{p.town.Name}: {where}\n    last seen {when}: {how}";
        }));
    }
}
