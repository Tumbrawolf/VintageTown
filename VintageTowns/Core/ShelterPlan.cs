using System.Collections.Generic;

namespace VintageTowns.Core;

/// <summary>The cover over a cooking fire out of doors (decision 659): a post on each of two opposite sides and a beam across
/// the top, with the other two sides left open.</summary>
public static class ShelterPlan
{
    /// <summary>How high above the fire the beam lies.</summary>
    public const int Height = 2;

    /// <summary>Logs the whole cover costs: three for the beam and one for the posts.</summary>
    public const int Logs = 4;

    /// <summary>The two posts, then the three pieces of beam, as steps from the fire.</summary>
    public static (List<(int x, int y, int z)> posts, List<(int x, int y, int z)> beam) Cells(bool alongX)
    {
        var posts = new List<(int, int, int)>();
        var beam = new List<(int, int, int)>();
        foreach (int side in new[] { -1, 1 })
            for (int y = 0; y < Height; y++)
                posts.Add(alongX ? (side, y, 0) : (0, y, side));
        for (int i = -1; i <= 1; i++) beam.Add(alongX ? (i, Height, 0) : (0, Height, i));
        return (posts, beam);
    }
}
