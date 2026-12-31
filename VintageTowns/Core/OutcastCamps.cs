using System;

namespace VintageTowns.Core;

/// <summary>Where a town's outcast camp lies (decision 629): somewhere far off, for most towns. Pure rules.</summary>
public static class OutcastCamps
{
    public const int Nearest = 600, Farthest = 4500;
    public const double NoneShare = 0.3;

    /// <summary>The camp's place for a town at <paramref name="x"/>, <paramref name="z"/>; null for the towns with none. The rolls run 0 to 1.</summary>
    public static (int x, int z)? Place(int x, int z, double whether, double distance, double heading)
    {
        if (whether < NoneShare) return null;
        double away = Nearest + distance * (Farthest - Nearest), angle = heading * 2 * Math.PI;
        return (x + (int)Math.Round(away * Math.Cos(angle)), z + (int)Math.Round(away * Math.Sin(angle)));
    }
}
