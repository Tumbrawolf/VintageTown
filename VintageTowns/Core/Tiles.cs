using System.Linq;

namespace VintageTowns.Core;

/// <summary>Fired clay roofs (decision 628): which shingles make which roof, and what takes the place of thatch. Pure rules.</summary>
public static class Tiles
{
    /// <summary>The colours a fired shingle may come out, as the game names them.</summary>
    public static readonly string[] Colours = { "black", "brown", "cream", "fire", "gray", "orange", "red", "tan" };
    public static readonly string[] Clays = { "blue", "red", "fire" };

    /// <summary>Raw shingles the town keeps shaping towards, how many a kiln takes and how many to a place in it.</summary>
    public const int Shingles = 48, PerKiln = 64, Stack = 16;

    /// <summary>Roof pieces in store past which no more are wanted.</summary>
    public const int Enough = 64;

    public static bool IsThatch(string path) => (path.StartsWith("slantedroofing-thatch-") || path.StartsWith("slantedroofingridge-thatch-"));
    public static bool IsRidge(string path) => path.StartsWith("slantedroofingridge-");

    /// <summary>The tiled block that takes the place of this thatch one, given the tiled piece in hand; null when it is the wrong piece.</summary>
    public static string? Instead(string thatch, string tile)
    {
        if (!IsThatch(thatch) || IsRidge(thatch) != IsRidge(tile)) return null;
        var parts = tile.Split('-');
        if (parts.Length < 2 || !parts[0].StartsWith("slantedroofing") || !parts[1].EndsWith("clay")) return null;
        return thatch.Replace("-thatch-", "-" + parts[1] + "-");
    }

    public static bool IsTile(string path) => path.Split('-') is { Length: > 1 } p && (p[0] is "slantedroofing" or "slantedroofingridge") && p[1].EndsWith("clay");
}
