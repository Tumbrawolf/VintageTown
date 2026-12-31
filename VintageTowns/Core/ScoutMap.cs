using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>What the scouts' map shows (decision 626): every thing the town knows of, as coloured spots round it. Pure rules.</summary>
public static class ScoutMap
{
    public const int Food = 0, Wood = 1, Stone = 2, Ore = 3, Plants = 4, Danger = 5, Other = 6;
    public static readonly string[] Groups = { "Food", "Wood and sticks", "Stone, flint and clay", "Ore and traces", "Reeds and grass", "Danger", "Other" };

    /// <summary>A spot, in blocks east and south of the town's middle.</summary>
    public record Spot(int Dx, int Dz, int Group);

    private static readonly (int group, string[] words)[] ByWord =
    {
        (Ore, new[] { "ore", "trace", "reading", "borax", "quartz" }),
        (Stone, new[] { "stone", "flint", "clay", "lime", "chalk", "marble", "sand", "gravel", "rock" }),
        (Wood, new[] { "timber", "stick", "branch", "tree", "log", "oak", "acacia", "resin" }),
        (Plants, new[] { "reed", "cattail", "papyrus", "grass", "tule", "sedge" }),
        (Food, new[] { "forage", "berr", "mushroom", "crop", "food", "fruit", "bee", "hive", "fish" }),
    };

    public static int GroupOf(string kind)
    {
        foreach (var (group, words) in ByWord)
            if (words.Any(w => kind.Contains(w, StringComparison.OrdinalIgnoreCase))) return group;
        return Other;
    }

    private static int GroupOf(SupplyKind kind) => kind switch
    {
        SupplyKind.Sticks or SupplyKind.Branches => Wood,
        SupplyKind.Stones or SupplyKind.Flint => Stone,
        SupplyKind.Reeds or SupplyKind.Grass or SupplyKind.Tule => Plants,
        _ => Food,
    };

    public static List<Spot> Spots(TownData town)
    {
        var c = town.Center;
        return town.Supplies.Select(n => new Spot(n.X - c.X, n.Z - c.Z, GroupOf(n.Kind)))
            .Concat(town.Finds.Select(f => new Spot(f.Pos.X - c.X, f.Pos.Z - c.Z, GroupOf(f.Kind))))
            .Concat(town.Threats.Select(f => new Spot(f.Pos.X - c.X, f.Pos.Z - c.Z, Danger)))
            .Distinct().ToList();
    }

    /// <summary>How many blocks from the middle to the edge of the map, so that every spot is on it: a round number.</summary>
    public static int Reach(IReadOnlyList<Spot> spots)
    {
        int far = spots.Count == 0 ? 0 : spots.Max(s => Math.Max(Math.Abs(s.Dx), Math.Abs(s.Dz)));
        return new[] { 128, 256, 512, 1024, 2048 }.FirstOrDefault(r => far <= r, 4096);
    }
}
