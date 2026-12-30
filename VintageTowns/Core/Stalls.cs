using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace VintageTowns.Core;

/// <summary>
/// Notices a town held up (decision 547): the same complaint from the same trade kept up for hours, or a building that has not
/// moved for a day. Times are in game hours. Told once, until it clears.
/// </summary>
public class StallWatch
{
    /// <summary>Hours of complaining before it counts, the most one gap between two reports adds, and how long silence takes to clear it.</summary>
    public const double Patience = 4, Step = 1, Forget = 24, Unmoved = 24;

    private class Mark
    {
        public double Held, Last, Since;
        public bool Told;
        public string Text = "", What = "";
    }

    private readonly Dictionary<(string town, string key), Mark> marks = new();

    private static readonly string[] Complaints = { "waiting", "no digging area", "no clay", "no field", "no lot", "town storage is full", "could not", "can't", "cannot", "nowhere", "Nothing was staked" };

    public static bool Worth(string reason) =>
        Complaints.Any(c => reason.StartsWith(c, StringComparison.OrdinalIgnoreCase)) && !reason.StartsWith("waiting for the town to settle") && !reason.StartsWith("waiting to retry") && reason != "not ready";   // a failed walk is tried again: no stall

    /// <summary>The complaint without the places, counts and what they do meanwhile, so the same one is told apart from a new one.</summary>
    public static string Plain(string reason)
    {
        int more = reason.IndexOf("; ", StringComparison.Ordinal);
        if (more > 0) reason = reason[..more];
        reason = Regex.Replace(reason, @" (at )?-?\d+(\.\d+)?(, ?-?\d+(\.\d+)?)+", "");
        return reason.Trim().TrimEnd('.');
    }

    /// <summary>Counts a complaint; true the one time it has been kept up long enough.</summary>
    public bool Report(string town, string who, string job, string reason, double hours)
    {
        string plain = Plain(reason);
        var key = (town, job + "|" + plain);
        if (!marks.TryGetValue(key, out var m) || hours - m.Last > Forget) marks[key] = m = new Mark { Last = hours, Since = hours };
        m.Held += Math.Clamp(hours - m.Last, 0, Step);
        m.Last = hours;
        m.Text = $"{who} ({job}): {plain}";
        if (m.Told || m.Held < Patience) return false;
        return m.Told = true;
    }

    /// <summary>How far a building has got; true the one time it has stayed exactly there for a day.</summary>
    public bool Progress(string town, string what, string signature, double hours)
    {
        var key = (town, "site");
        if (!marks.TryGetValue(key, out var m) || m.What != signature)
        {
            marks[key] = new Mark { What = signature, Since = hours, Last = hours };
            return false;
        }
        m.Last = hours;
        if (m.Told || hours - m.Since < Unmoved) return false;
        m.Text = $"the {what} has not moved for a day";
        return m.Told = true;
    }

    public void Moved(string town) => marks.Remove((town, "site"));

    /// <summary>What holds a town up now, longest first.</summary>
    public IEnumerable<string> Current(string town, double hours) =>
        marks.Where(e => e.Key.town == town && e.Value.Told && hours - e.Value.Last <= Forget)
            .OrderBy(e => e.Value.Since).Select(e => $"{e.Value.Text} (since day {e.Value.Since / 24:0})").ToList();
}
