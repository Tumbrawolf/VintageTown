using System;
using System.Collections.Generic;

namespace VintageTowns.Core;

/// <summary>
/// The reading a prospector takes as with a prospecting pick (decision 586): what is likely under a wide stretch of land, beside
/// what they find in the rock under their feet.
/// </summary>
public static class Prospecting
{
    /// <summary>What a reading's finds are called, after the ore.</summary>
    public const string Reading = " reading";
    /// <summary>The least a reading holds to be worth noting, and the least that counts as more than a trace.</summary>
    public const double Mention = 0.002, Worth = 0.025;
    /// <summary>How far down a prospector finds ore in the rock.</summary>
    public const int Depth = 80;

    private static readonly string[] Levels = { "a trace", "very poor", "poor", "decent", "high", "very high", "ultra high" };

    /// <summary>How strong a reading is, 0 to 6, from the game's own measure of it.</summary>
    public static int Level(double factor) => factor < Worth ? 0 : 1 + (int)Math.Clamp(factor * 7.5, 0, 5);

    public static string LevelName(int level) => Levels[Math.Clamp(level, 0, Levels.Length - 1)];
}
