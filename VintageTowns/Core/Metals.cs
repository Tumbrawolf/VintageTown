using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>A bronze, and the nuggets of each metal that one tool head's worth of it takes.</summary>
public record Alloy(string Metal, (string Part, int Nuggets)[] Parts);

/// <summary>The metals a town mines and the bronzes it makes of them (decision 611). Pure rules.</summary>
public static class Metals
{
    private static readonly (string Metal, string[] Minerals)[] Ores =
    {
        ("copper", new[] { "nativecopper", "malachite" }), ("tin", new[] { "cassiterite" }), ("bismuth", new[] { "bismuthinite" }),
        ("zinc", new[] { "sphalerite" }), ("gold", new[] { "nativegold", "quartz_nativegold" }),
        ("silver", new[] { "nativesilver", "quartz_nativesilver", "galena_nativesilver" }), ("lead", new[] { "galena" }),
    };
    private static readonly string[] Grades = { "poor", "medium", "rich", "bountiful" };

    public static readonly string[] Bronzes = { "tinbronze", "bismuthbronze", "blackbronze" };

    /// <summary>Within the game's own proportions, the one it takes least to find first.</summary>
    public static readonly Alloy[] Alloys =
    {
        new("tinbronze", new[] { ("copper", 18), ("tin", 2) }),
        new("bismuthbronze", new[] { ("copper", 12), ("zinc", 5), ("bismuth", 3) }),
        new("blackbronze", new[] { ("copper", 16), ("silver", 2), ("gold", 2) }),
    };

    /// <summary>How many nuggets of a metal a town goes on looking for.</summary>
    public static int Wanted(string metal) => metal switch { "tin" => 12, "zinc" => 30, "bismuth" => 18, "gold" or "silver" => 12, _ => 0 };

    /// <summary>The mineral named by an ore, loose ore or nugget code, or by a scout's or prospector's note.</summary>
    public static string Mineral(string pathOrKind)
    {
        if (pathOrKind.EndsWith(" ore")) return pathOrKind[..^4];
        if (pathOrKind.EndsWith(" traces")) return pathOrKind[..^7];
        var parts = pathOrKind.Split('-');
        if (parts.Length > 2 && parts[0] == "ore" && Grades.Contains(parts[1])) return parts[2];
        return parts.Length > 1 && parts[0] is "ore" or "looseores" or "nugget" ? parts[1] : pathOrKind;
    }

    public static string? OfMineral(string mineral) => mineral == Quartz ? Quartz : Ores.FirstOrDefault(o => o.Minerals.Contains(mineral)).Metal;

    /// <summary>Not a metal, but dug like one when the lanterns want their glass (decision 614).</summary>
    public const string Quartz = "quartz";
    public static string? Of(string pathOrKind) => OfMineral(Mineral(pathOrKind));

    /// <summary>The nugget an ore breaks into: gold and silver come out of the quartz or galena they sit in.</summary>
    public static string NuggetOf(string mineral) => mineral.Contains("_native") ? mineral.Substring(mineral.IndexOf('_') + 1) : mineral;

    /// <summary>
    /// The metals worth going after: copper always, and the rest of the first bronze whose other metals are all held or have been
    /// seen somewhere, as far as they are still short.
    /// </summary>
    public static List<string> Sought(Func<string, bool> known, Func<string, int> held)
    {
        var sought = new List<string> { "copper" };
        foreach (var alloy in Alloys)
        {
            var others = alloy.Parts.Select(p => p.Part).Where(p => p != "copper").ToList();
            if (!others.All(p => held(p) > 0 || known(p))) continue;
            sought.AddRange(others.Where(p => held(p) < Wanted(p)));
            break;
        }
        return sought;
    }
}
