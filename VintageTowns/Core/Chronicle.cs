using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// The books a town keeps (decisions 679, 698, 699): each year's leader writes it up, mostly truly but coloured by how honest
/// they are, and beside those stand books that have nothing to do with the town.
/// </summary>
public static class Chronicle
{
    public const string History = "history";

    /// <summary>How far a leader can be believed: 0 boasts, 1 shades things, 2 sets it down as it was.</summary>
    public static int Honesty(string id)
    {
        uint hash = 2166136261;
        foreach (char c in id) hash = (hash ^ c) * 16777619;
        return (int)((hash >> 11) % 3);
    }

    private static readonly string[] Bad = { "died", "left", "Nobody", "want of food", "short", "fell", "ruin" };

    /// <summary>A leader's account of one year, from what the town itself noted in it.</summary>
    public static BookData Year(TownData town, NpcData leader, int year, int daysPerYear)
    {
        int honesty = Honesty(leader.Id), hidden = 0;
        var lines = new List<string>();
        int length = Math.Max(1, daysPerYear);
        // Years are told from the town's founding, whatever the world's calendar says
        int own = year - (int)Math.Floor(town.FoundedTotalDays / length) + 1;
        foreach (var entry in town.History.Where(h => (int)Math.Floor(h.TotalDays / length) == year))
        {
            bool ill = Bad.Any(w => entry.Text.Contains(w, StringComparison.OrdinalIgnoreCase));
            // The worst is left out by those who would rather it had not happened
            if (ill && (honesty == 0 || honesty == 1 && hidden++ % 2 == 0)) continue;
            string text = entry.Text.TrimEnd('.');
            if (honesty < 2) text = Regex.Replace(text, @"\b\d+\b", m => (int.Parse(m.Value) * (honesty == 0 ? 3 : 2) - (honesty == 1 ? int.Parse(m.Value) / 2 : 0)).ToString());
            if (honesty == 0 && !ill && lines.Count % 2 == 0) text = "By my counsel it came about that: " + text;
            lines.Add(text + ".");
        }
        string opening = honesty == 0 ? $"Set down by {Couples.FullName(leader)}, under whose good leading {town.Name} prospered."
            : $"Set down by {Couples.FullName(leader)}, who leads {town.Name} this year.";
        string closing = lines.Count == 0 ? "It was a quiet year." : honesty == 0 ? "No town was ever better kept." : "";
        return new BookData
        {
            Kind = History, Year = year, Title = $"{town.Name}, year {own}", Author = Couples.FullName(leader),
            Text = string.Join("\n\n", new[] { opening }.Concat(lines).Append(closing).Where(s => s != "")),
        };
    }

    /// <summary>
    /// At the turn of a year: the year just ended is written by whoever led it, and a vote is held for the next. Returns the book,
    /// if one was written.
    /// </summary>
    public static BookData? Turn(TownData town, int day, int daysPerYear, Random rng)
    {
        int year = day / Math.Max(1, daysPerYear);
        if (!Leaders.Due(town, year)) return null;
        // The first year is written only once it is over; if its leader is gone, the next one writes it
        int ended = town.LeaderYear != 0 && town.LeaderYear != year + 1 ? town.LeaderYear - 1 : -1;
        var old = Leaders.Of(town);
        var chosen = Leaders.Elect(town, year, rng);
        BookData? written = null;
        if (ended >= 0 && (old ?? chosen) is { } author && !town.Books.Any(b => b.Kind == History && b.Year == ended))
            town.Books.Add(written = Year(town, author, ended, daysPerYear));
        if (chosen != null) TownRegistry.Record(town, day, $"{Couples.FullName(chosen)} was chosen to lead {town.Name}.");
        return written;
    }

    /// <summary>The other books on a town's shelf: a few of these, its own choosing.</summary>
    public static void Stock(TownData town, Random rng, int count)
    {
        var left = Others.Where(o => town.Books.All(b => b.Title != o.title)).ToList();
        for (int i = 0; i < count && left.Count > 0; i++)
        {
            var (kind, title, author, text) = left[rng.Next(left.Count)];
            left.RemoveAll(o => o.title == title);
            town.Books.Add(new BookData { Kind = kind, Title = title, Author = author, Text = text });
        }
    }

    public static readonly (string kind, string title, string author, string text)[] Others =
    {
        ("tale", "The Miller Who Weighed the Wind", "told at many fires",
            "A miller, cheated once too often, swore he would sell nothing he could not weigh. When the wind stopped and his sails hung still, a stranger offered to sell him a sack of it.\n\n\"Weigh it,\" said the stranger. The miller set the sack on his scales and it weighed nothing at all. \"Then it costs nothing,\" said the miller, and took it, and the stranger has been waiting to be paid ever since."),
        ("tale", "Why the Heron Stands on One Leg", "a children's telling",
            "The heron lent one leg to the reed, who wanted to walk. The reed walked as far as the next pond and liked it there. The heron is still waiting where they shook on it, and will not set the other foot down until the debt is paid."),
        ("notes", "On Keeping Roots", "a careful hand",
            "Turnips keep in the cool and dark, and longest in a vessel below ground. Brush the soil off but do not wash them.\n\nOnion skins laid over them ward off rot. (This last has not served me well.)"),
        ("notes", "Of Clay and Fire", "a potter",
            "Let the pot dry a full day before it sees the pit. Fire slow at first. A pot that sings in the fire will crack; one that sings after is sound.\n\nNever fire on a day that a crow lands on the woodpile."),
        ("travel", "Seven Days East", "a walker",
            "On the third day I came to a town where every roof was new and nobody would say what became of the old ones. On the fifth, salt flats, which I had been told were not there.\n\nOn the seventh I turned back, having been promised a river of warm water a day further on, which I did not believe, and have wondered about since."),
        ("travel", "Roads I Would Not Take Again", "a trader without a cart",
            "Beware the gravel bench south of the marsh: the ground is hollow. The people at the ford are kind but count their spoons. There is said to be a walled town in the hills whose gate opens only to those carrying seed."),
        ("diary", "A Small Book With a Torn Cover", "unsigned",
            "Rain. Mended the door.\n\nRain. The door again.\n\nSaw them by the well and did not speak.\n\nFine all day. Spoke. It was nothing, only about the weather, and I have been happy since."),
        ("diary", "Days of a Digger", "unsigned",
            "The pit is deeper than yesterday and so am I. Found a stone shaped like an ear and told it my opinion of the leader. It kept the secret better than Aunt would."),
    };
}
