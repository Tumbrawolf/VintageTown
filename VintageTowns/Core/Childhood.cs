using System;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>Childhood (decision 648): small children play; from half way to grown they also do light work close to town.</summary>
public static class Childhood
{
    /// <summary>What a child carries before taking it in.</summary>
    public const int ArmLoad = 12;

    /// <summary>How far from the town square a child goes for anything, each way.</summary>
    public const int Range = 40;

    /// <summary>A child works at this share of an adult's speed.</summary>
    public const float Pace = 0.6f;

    public static bool Helps(NpcData n, int day, double growDays) => n.Child && day - n.BornDay >= growDays / 2;

    /// <summary>The rest of the day is their own.</summary>
    public static bool WorkHours(double hour) => hour >= 8 && hour < 15;

    public static bool PlayHours(double hour) => hour >= 7 && hour < 19;

    public static bool Near(BlockCoord centre, int x, int z) => Math.Abs(x - centre.X) <= Range && Math.Abs(z - centre.Z) <= Range;
}
