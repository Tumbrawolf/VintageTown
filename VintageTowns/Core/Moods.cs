using System;

namespace VintageTowns.Core;

/// <summary>
/// How a person's spirits work (docs/MORALE.md): 0 to 100, drifting each day toward where their life
/// puts them, with memories of events on top that fade.
/// </summary>
public static class Moods
{
    public const double Middle = 50;

    /// <summary>Where an ordinary person with nothing going for or against them settles. Good living lifts them to the middle.</summary>
    public const double Plain = 41;

    /// <summary>Share of the gap closed each day.</summary>
    public const double Drift = 0.12;

    /// <summary>How far housemates and neighbours pull each other, as a share of the difference.</summary>
    public const double Company = 0.15;

    public static string Word(double mood) =>
        mood < 20 ? "miserable" : mood < 35 ? "low" : mood < 65 ? "steady" : mood < 80 ? "cheerful" : "joyful";

    /// <summary>Work speed: 0.8 when miserable to 1.1 when joyful.</summary>
    public static double WorkSpeed(double mood) =>
        mood < 20 ? 0.8 : mood < 35 ? 0.9 : mood < 65 ? 1 : mood < 80 ? 1.05 : 1.1;

    /// <summary>Chance of skipping a day's work. Nobody skips when the town is short of food or under threat.</summary>
    public static double SkipChance(double mood, bool emergency) => emergency ? 0 : mood < 20 ? 0.33 : mood < 35 ? 0.15 : 0;

    /// <summary>Whether they'll still help outside their own job. In an emergency everyone does.</summary>
    public static bool Helps(double mood, bool emergency) => emergency || mood >= 35;

    /// <summary>One day's change.</summary>
    /// <param name="nature">Their natural leaning, about -20 (gloomy) to 20 (cheerful).</param>
    /// <param name="life">Everything about how they're living now, added up.</param>
    /// <param name="company">Average mood of the people around them.</param>
    /// <param name="steadiness">0.6 (takes things hard) to 1.4 (unshaken).</param>
    public static double NextDay(double mood, double nature, double life, double company, double steadiness)
    {
        double target = Plain + nature + life / Math.Max(0.1, steadiness) + (company - Middle) * Company;
        return Math.Clamp(mood + (target - mood) * Drift, 0, 100);
    }

    /// <summary>What food does to spirits. <paramref name="kinds"/> is how many of the five kinds were eaten lately.</summary>
    public static double Food(double daysShort, int kinds) =>
        daysShort >= 7 ? -35 : daysShort >= 3 ? -25 : daysShort >= 1 ? -12 : 4 + 2 * Math.Clamp(kinds - 1, 0, 3);
}
