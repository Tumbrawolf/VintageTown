using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>
/// One thing a townsperson may say (docs/TALK.md section 7), and when it is true. A condition left out always holds. The words
/// themselves are in the language files, under "talk-" and the id.
/// </summary>
public sealed class TalkLine
{
    public string Id { get; set; } = "";
    public string Topic { get; set; } = "";
    public string? Job { get; set; }
    public string[]? Mood { get; set; }
    public string? Season { get; set; }
    /// <summary>The standing word the listener must have at least, or at most.</summary>
    public string? AtLeast { get; set; }
    public string? AtMost { get; set; }
    public double? FoodUnder { get; set; }
    public double? FoodOver { get; set; }
    public bool? Raining { get; set; }
    public bool? Evening { get; set; }
    public bool? Hungry { get; set; }
    public bool? Bereaved { get; set; }
    public bool? Building { get; set; }
    /// <summary>A child's line. Children say only these, and grown people none of them.</summary>
    public bool Child { get; set; }
    public double Weight { get; set; } = 1;
}

/// <summary>What is true of the speaker and the town at the moment of speaking.</summary>
public sealed record TalkFacts(string Job, string Mood, double Opinion, double FoodDays, string Season, bool Raining, bool Evening,
    bool Hungry, bool Bereaved, bool Building, bool Child);

/// <summary>Picks what a townsperson says. Pure rules.</summary>
public static class Talk
{
    public const string Greet = "greet", How = "how", Work = "work", Help = "help", News = "news", Place = "place";

    /// <summary>Lines kept as heard, per player, before the oldest is forgotten.</summary>
    private const int Remembered = 200;

    /// <summary>Whether this person will talk of that at all with someone they think this well of (docs/TALK.md section 2).</summary>
    public static bool Open(string topic, double opinion)
    {
        int rank = Standing.Rank(Standing.Word(opinion));
        return topic switch
        {
            Greet => true,
            How => rank > Standing.Rank("Hated"),
            Work or Help => rank >= Standing.Rank("Stranger"),
            _ => rank >= Standing.Rank("Known"),
        };
    }

    public static bool Fits(TalkLine line, TalkFacts facts)
    {
        int rank = Standing.Rank(Standing.Word(facts.Opinion));
        return line.Child == facts.Child
            && (line.Job == null || line.Job == facts.Job)
            && (line.Mood == null || line.Mood.Contains(facts.Mood))
            && (line.Season == null || line.Season == facts.Season)
            && (line.AtLeast == null || rank >= Standing.Rank(line.AtLeast))
            && (line.AtMost == null || rank <= Standing.Rank(line.AtMost))
            && (line.FoodUnder == null || facts.FoodDays < line.FoodUnder)
            && (line.FoodOver == null || facts.FoodDays > line.FoodOver)
            && (line.Raining == null || line.Raining == facts.Raining)
            && (line.Evening == null || line.Evening == facts.Evening)
            && (line.Hungry == null || line.Hungry == facts.Hungry)
            && (line.Bereaved == null || line.Bereaved == facts.Bereaved)
            && (line.Building == null || line.Building == facts.Building);
    }

    /// <summary>A line that says more about this moment is likelier than one that would do at any time.</summary>
    private static double Pull(TalkLine line)
    {
        int told = 0;
        if (line.Job != null) told++;
        if (line.Mood != null) told++;
        if (line.Season != null) told++;
        if (line.FoodUnder != null) told += 3;
        if (line.FoodOver != null) told++;
        if (line.Raining != null) told++;
        if (line.Evening != null) told++;
        if (line.Hungry != null) told += 3;
        if (line.Bereaved != null) told += 3;
        if (line.Building != null) told++;
        return line.Weight * (1 + told);
    }

    /// <summary>
    /// A line for the topic that is true now: one not heard before if there is any, and otherwise the one heard longest ago. Null
    /// when nothing fits. The line chosen is added to <paramref name="heard"/>.
    /// </summary>
    public static TalkLine? Pick(IReadOnlyList<TalkLine> lines, string topic, TalkFacts facts, List<string> heard, double roll)
    {
        var fitting = lines.Where(l => l.Topic == topic && Fits(l, facts)).ToList();
        if (fitting.Count == 0) return null;
        var fresh = fitting.Where(l => !heard.Contains(l.Id)).ToList();
        TalkLine chosen = fresh.Count == 0 ? fitting.OrderBy(l => heard.IndexOf(l.Id)).First() : fresh[fresh.Count - 1];
        if (fresh.Count > 0)
        {
            double at = Math.Clamp(roll, 0, 1) * fresh.Sum(Pull);
            foreach (var line in fresh)
            {
                at -= Pull(line);
                if (at <= 0) { chosen = line; break; }
            }
        }
        heard.Remove(chosen.Id);
        heard.Add(chosen.Id);
        if (heard.Count > Remembered) heard.RemoveAt(0);
        return chosen;
    }
}
