namespace VintageTowns.Core.Walking;

/// <summary>
/// Where someone's feet really are against the cells a route is made of. On the slope of a roof they stand half a block low
/// in their cell, so an ordinary step up is half as high again.
/// </summary>
public static class Footing
{
    /// <summary>Well below both the place they are heading for and the one they came from: they have come off something.</summary>
    public static bool Fell(int nextY, int cameFromY, double feetY) => nextY - feetY > 1.3 && cameFromY - feetY > 0.75;

    /// <summary>A step up that is more than anyone can jump from where their feet are, though the route counts it as one.</summary>
    public static bool TooHighToJump(int nextY, double feetY) => nextY - feetY > 1.2 && nextY - feetY < 1.8;
}
