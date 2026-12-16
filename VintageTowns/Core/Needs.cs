using System;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// Needs are worked out from timestamps, not ticked, so they're correct for NPCs that
/// weren't loaded (the same catch-up approach the game uses for crops).
/// </summary>
public static class Needs
{
    /// <summary>Hours from fully fed to hunger 1.0.</summary>
    public const double HoursUntilHungry = 24;

    /// <summary>How much one food item lowers hunger.</summary>
    public const double HungerPerMeal = 0.5;

    /// <summary>0 = just ate; 1 = a full day without food; keeps rising after that.</summary>
    public static double Hunger(NpcData npc, double nowTotalHours) =>
        Math.Max(0, (nowTotalHours - npc.LastFedTotalHours) / HoursUntilHungry);

    public static void Eat(NpcData npc, double nowTotalHours)
    {
        double newHunger = Math.Max(0, Hunger(npc, nowTotalHours) - HungerPerMeal);
        npc.LastFedTotalHours = nowTotalHours - newHunger * HoursUntilHungry;
    }

    /// <summary>True if the hour falls in the sleep window (which may wrap past midnight).</summary>
    public static bool IsSleepTime(double hourOfDay, double bedtimeHour, double wakeHour) =>
        bedtimeHour > wakeHour
            ? hourOfDay >= bedtimeHour || hourOfDay < wakeHour
            : hourOfDay >= bedtimeHour && hourOfDay < wakeHour;
}
