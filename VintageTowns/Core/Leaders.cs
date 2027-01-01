using System;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// A town's leader (decisions 681, 701): any grown townsperson, voted in afresh each game year, the long-standing and the content
/// being likelier.
/// </summary>
public static class Leaders
{
    public static NpcData? Of(TownData town) => town.Npcs.FirstOrDefault(n => n.Id == town.LeaderId);

    /// <summary>Whether a vote is owed: a new year, or the leader gone.</summary>
    public static bool Due(TownData town, int year) => town.LeaderYear != year + 1 || Of(town) == null;

    public static NpcData? Elect(TownData town, int year, Random rng)
    {
        var grown = town.Npcs.Where(n => !n.Child && !n.OnTrial).ToList();
        town.LeaderYear = year + 1;
        if (grown.Count == 0) { town.LeaderId = ""; return null; }
        // Earlier on the town's list is longer in the town
        var weights = grown.Select((n, i) => 1 + Math.Max(0, n.Mood) / 25.0 + 2.0 * (grown.Count - i) / grown.Count).ToList();
        double roll = rng.NextDouble() * weights.Sum();
        int pick = 0;
        while (pick < grown.Count - 1 && (roll -= weights[pick]) > 0) pick++;
        town.LeaderId = grown[pick].Id;
        return grown[pick];
    }
}
