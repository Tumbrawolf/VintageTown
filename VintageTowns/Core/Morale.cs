using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// Applies the mood rules in <see cref="Moods"/> to a town's people once a game day (docs/MORALE.md, build
/// step 1). Decision 175: for now mood comes from food, beds and the memory of a death in town.
/// </summary>
public static class Morale
{
    public const double MemoryHalfLifeDays = 14;

    /// <summary>A death costs the town this much spirit, shared out: -10 each in a town of 10.</summary>
    public const double DeathShared = 100;

    /// <summary>Memories weaker than this are forgotten.</summary>
    public const double ForgetBelow = 0.5;

    /// <summary>After a long absence only this many days are worked through; moods have long settled by then.</summary>
    public const int MaxCatchUpDays = 60;

    /// <summary>Housing, for now only bed or none (MORALE.md section 2: longhouse +1, no bed -8).</summary>
    public const double WithBed = 1, WithoutBed = -8;

    /// <summary>Gives someone their nature and steadiness and starts them steady. Does nothing if they have them.</summary>
    public static void Settle(NpcData p, Random rng)
    {
        if (p.Steadiness > 0) return;
        p.Nature = (rng.NextDouble() + rng.NextDouble() - 1) * 20;     // most people near the middle
        p.Steadiness = 0.6 + 0.8 * rng.NextDouble();
        p.Mood = Moods.Middle;
    }

    public static double Faded(MoodMemory m, double day) =>
        m.Effect * Math.Pow(0.5, Math.Max(0, day - m.Day) / MemoryHalfLifeDays);

    /// <summary>Everything about how they're living now, added up.</summary>
    public static double Life(NpcData p, double day) =>
        Moods.Food(p.DaysShort, 1)                       // variety comes with cooking (MORALE.md step 2)
        + (p.HasBed ? WithBed : WithoutBed)
        + (p.HasBowl ? 1 : 0)                            // their own bowl to eat from
        + p.Memories.Sum(m => Faded(m, day));

    /// <summary>
    /// Works out every day since moods were last updated, up to <paramref name="today"/>. Who went hungry is
    /// judged from hunger now, for each day worked through: a town catching up after time away has just been fed.
    /// </summary>
    /// <param name="hungerNow">Each person's hunger now (see <see cref="Needs.Hunger"/>).</param>
    public static void UpTo(TownData town, int today, Func<NpcData, double> hungerNow, Random rng)
    {
        foreach (var p in town.Npcs) Settle(p, rng);
        if (town.MoodDay == 0) town.MoodDay = today - 1;
        int from = Math.Max(town.MoodDay + 1, today - MaxCatchUpDays + 1);
        for (int day = from; day <= today; day++) OneDay(town, day, hungerNow, rng);
        town.MoodDay = Math.Max(town.MoodDay, today);
    }

    public static void OneDay(TownData town, int day, Func<NpcData, double> hungerNow, Random rng)
    {
        var before = town.Npcs.ToDictionary(p => p, p => p.Mood);
        foreach (var p in town.Npcs)
        {
            var others = town.Npcs.Where(o => o != p).ToList();
            double company = others.Count == 0 ? Moods.Middle : others.Average(o => before[o]);
            p.DaysShort = hungerNow(p) >= 1 ? p.DaysShort + 1 : 0;
            if (!p.MoodPinned) p.Mood = Moods.NextDay(p.Mood, p.Nature, Life(p, day), company, p.Steadiness);
            p.Memories.RemoveAll(m => Math.Abs(Faded(m, day)) < ForgetBelow);
            // Decided each morning; whether they actually stay home also depends on rallying (IsOff)
            p.OffOnDayPlusOne = rng.NextDouble() < Moods.SkipChance(p.Mood, emergency: false) ? day + 1 : 0;
        }
    }

    /// <summary>Whether they're skipping work today. In an emergency everyone works.</summary>
    public static bool IsOff(NpcData p, int day, bool rallying) => !rallying && p.OffOnDayPlusOne == day + 1;

    /// <summary>Everyone left in town remembers a death. Call after the dead person is off the list.</summary>
    public static void Grieve(TownData town, string who, double day)
    {
        int townSize = town.Npcs.Count + 1;
        foreach (var p in town.Npcs)
            p.Memories.Add(new MoodMemory { Day = day, Effect = -DeathShared / townSize, What = who + " died" });
    }

    public static string Describe(NpcData p) => p.Steadiness <= 0 ? "mood not known yet" : $"{Moods.Word(p.Mood)} ({p.Mood:0})";
}
