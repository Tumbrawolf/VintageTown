using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>One kind of goods a storage area can be given: the goods the game already stacks on the ground.</summary>
public record StorageKind(string Key, string Label, string Prefix, bool Exact)
{
    public bool Matches(string code) => Exact ? code == Prefix : code.StartsWith(Prefix, StringComparison.Ordinal);
}

/// <summary>
/// Marked storage areas (decision 418): the player marks a rectangle and picks what it holds; those goods lie there in ground stacks.
/// Every other row is left clear to walk in.
/// </summary>
public static class StorageAreas
{
    public static readonly StorageKind[] Kinds =
    {
        new("firewood", "Firewood", "game:firewood", true),
        new("sticks", "Sticks", "game:stick", true),
        new("stones", "Stones", "game:stone-", false),
        new("planks", "Planks", "game:plank-", false),
        new("ore", "Ore", "game:ore-", false),
    };

    public static StorageKind? Kind(string key) => Kinds.FirstOrDefault(k => k.Key == key);

    /// <summary>
    /// The patch a town without a storage shed lays out in its square: anything that stacks on the ground (decision 529). Not one
    /// of the kinds a player picks.
    /// </summary>
    public const string Laid = "laid";

    public static string? Label(string key) => key == Laid ? "Anything that stacks" : Kind(key)?.Label;

    public static bool Accepts(string key, string code) => Kind(key)?.Matches(code) == true;

    /// <summary>The columns stacks go in: every other row, starting with the north one, leaving out the corner marker posts.</summary>
    public static IEnumerable<(int x, int z)> Cells(WorkArea area)
    {
        for (int z = area.MinZ; z <= area.MaxZ; z += 2)
            for (int x = area.MinX; x <= area.MaxX; x++)
                if (!area.Posts || !(x == area.CornerA.X && z == area.CornerA.Z) && !(x == area.CornerB.X && z == area.CornerB.Z))
                    yield return (x, z);
    }
}
