using System;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// Needs are worked out from timestamps, not ticked, so they're correct for NPCs that
/// weren't loaded (the same catch-up approach the game uses for crops).
/// </summary>
public static class Needs
{
    /// <summary>A steady personal walking pace, from 1 - variety to 1 + variety, worked out from their id so it never changes.</summary>
    public static double WalkPace(string npcId, double variety)
    {
        uint h = 2166136261;
        foreach (char c in npcId) h = (h ^ c) * 16777619;
        return 1 + variety * (h % 2001 / 1000.0 - 1);
    }

    /// <summary>Hours from fully fed to hunger 1.0.</summary>
    public const double HoursUntilHungry = 24;

    /// <summary>
    /// Hunger never counts higher than this, so nobody needs more than two days' food to recover,
    /// however long it's been.
    /// </summary>
    public const double MaxHunger = 2;

    /// <summary>A meal ends once hunger is down to this.</summary>
    public const double FullEnough = 0.05;

    /// <summary>0 = just ate; 1 = a full day without food; 2 = the most it can be.</summary>
    public static double Hunger(NpcData npc, double nowTotalHours) =>
        npc.OnTrial ? 0 : Math.Clamp((nowTotalHours - npc.LastFedTotalHours) / HoursUntilHungry, 0, MaxHunger);

    public static void SetHunger(NpcData npc, double hunger, double nowTotalHours) =>
        npc.LastFedTotalHours = nowTotalHours - Math.Clamp(hunger, 0, MaxHunger) * HoursUntilHungry;

    /// <summary>Eating food worth <paramref name="satiety"/>; a person needs <paramref name="satietyPerDay"/> a day.</summary>
    public static void Eat(NpcData npc, double satiety, double satietyPerDay, double nowTotalHours) =>
        // Those in from the camps ration, and make food go twice as far (decision 726)
        SetHunger(npc, Hunger(npc, nowTotalHours) - satiety / (npc.Guest == "" ? 1 : CampLife.Ration) / Math.Max(1, satietyPerDay), nowTotalHours);

    /// <summary>
    /// How much food (satiety) a town eats from its stores for the days nobody was near: what its people
    /// needed, but never below <paramref name="keepDays"/> days' food.
    /// </summary>
    public static double FoodEatenWhileAway(int people, double daysAway, double stock, double satietyPerDay, double keepDays)
    {
        double perDay = people * satietyPerDay;
        return Math.Clamp(stock - keepDays * perDay, 0, Math.Max(0, daysAway) * perDay);
    }

    /// <summary>
    /// Hunger after time away: fine if the stores covered it, otherwise hungry, but never worse than a
    /// day without food. Nobody starves while no player is near.
    /// </summary>
    public static double HungerAfterAway(double eaten, int people, double daysAway, double satietyPerDay)
    {
        double needed = people * daysAway * satietyPerDay;
        double covered = needed <= 0 ? 1 : Math.Clamp(eaten / needed, 0, 1);
        return 1 - 0.75 * covered;
    }

    /// <summary>True if the hour falls in the sleep window (which may wrap past midnight).</summary>
    public static bool IsSleepTime(double hourOfDay, double bedtimeHour, double wakeHour) =>
        bedtimeHour > wakeHour
            ? hourOfDay >= bedtimeHour || hourOfDay < wakeHour
            : hourOfDay >= bedtimeHour && hourOfDay < wakeHour;
}
