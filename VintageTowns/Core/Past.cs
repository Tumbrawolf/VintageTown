using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// The years a town had before anyone saw it (decisions 675, 693, 694, 695): people come, pair, have children, go short, fall
/// sick and die, each year's leader writes it up, and about one town in six did not last.
/// </summary>
public static class Past
{
    private const double HardYear = 0.18, Fire = 0.06, Storm = 0.1, Sickness = 0.1, Coming = 0.5, Pairing = 0.5, Child = 0.35, Leaving = 0.4;
    public const int GrownAfter = 3, Fewest = 3, Near = 5, Far = 20;

    /// <summary>One to five years for a town near spawn, up to twenty for one far out.</summary>
    public static int Years(double fromSpawn, int far, Random rng)
    {
        double along = Math.Clamp((fromSpawn - 1000) / Math.Max(1, far - 1000), 0, 1);
        return 1 + rng.Next(Near + (int)Math.Round((Far - Near) * along));
    }

    /// <summary>
    /// Lives the town through its years. Returns the day it fell, for a ruin, or 0. Those of a fallen town are left in it: they are
    /// taken away once it has been built, by <see cref="Fall"/>.
    /// </summary>
    public static int Run(TownData town, int today, int daysPerYear, int years, bool ruin, int most, Random rng, Func<NpcData> newPerson)
    {
        int length = Math.Max(1, daysPerYear), founded = today - years * length;
        // What has been noted while founding it belongs to its first day
        foreach (var entry in town.History) entry.TotalDays = founded;
        town.FoundedTotalDays = founded;
        int last = (int)Math.Floor((today - 1) / (double)length), first = (int)Math.Floor(founded / (double)length);
        int fallsIn = ruin ? first + Math.Max(0, years / 2 + rng.Next(Math.Max(1, years - years / 2))) : int.MaxValue;
        int fell = 0;

        for (int year = first; year <= last && fell == 0; year++)
        {
            int from = Math.Max(founded, year * length), to = Math.Min(today, (year + 1) * length);
            if (to <= from) continue;
            int at = from;
            // Each thing in a year happens after the one before
            int Then() => at = Math.Min(to - 1, at + 1 + rng.Next(Math.Max(1, (to - at) / 3)));
            void Note(string text, bool lasting = false) => TownRegistry.Record(town, Then(), text, lasting);
            void Die(string cause)
            {
                if (town.Npcs.Count <= Fewest) return;
                var grown = town.Npcs.Where(n => !n.Child).ToList();
                if (grown.Count > 0) TownRegistry.RemoveDead(town, grown[rng.Next(grown.Count)], Then(), cause);
            }

            foreach (var child in town.Npcs.Where(n => n.Child && from - n.BornDay >= GrownAfter * length)) child.Child = false;
            if (Leaders.Elect(town, year, rng) is { } chosen) Note($"{Couples.FullName(chosen)} was chosen to lead {town.Name}.");
            var leader = Leaders.Of(town);

            while (town.Npcs.Count < Fewest || town.Npcs.Count < most && rng.NextDouble() < Coming)
            {
                var came = newPerson();
                Note($"{Couples.FullName(came)} came to live in {town.Name}.");
                if (rng.NextDouble() < 0.5) break;
            }
            if (rng.NextDouble() < HardYear)
            {
                Note("A hard winter came and food ran short.", true);
                for (int i = rng.Next(3); i > 0; i--) Die("hunger");
                if (town.Npcs.Count > Fewest && rng.NextDouble() < Leaving)
                {
                    var gone = town.Npcs.LastOrDefault(n => !n.Child && n.PartnerId == "");
                    if (gone != null) { town.Npcs.Remove(gone); town.Camped.Add(Couples.FullName(gone)); Note($"{Couples.FullName(gone)} left for want of food.", true); }
                }
            }
            if (rng.NextDouble() < Fire) Note("A fire took part of a roof before it was put out.");
            if (rng.NextDouble() < Storm) Note("A great storm stripped the thatch.");
            if (rng.NextDouble() < Sickness)
            {
                Note("A sickness went round.", true);
                for (int i = rng.Next(3); i > 0; i--) Die("sickness");
            }
            if (Couples.Pair(town, Then(), Pairing, rng.NextDouble, rng.Next) is var (a, b))
                Note($"{a.Name} and {b.Name} became a couple.");
            foreach (var parent in town.Npcs.Where(n => n.PartnerId != "" && !n.Child).ToList())
            {
                if (Couples.PartnerOf(town, parent) is not { } other || string.CompareOrdinal(parent.Id, other.Id) > 0) continue;
                if (town.Npcs.Count >= most || rng.NextDouble() >= Child) continue;
                var born = newPerson();
                int day = Then();
                Births.Adopt(born, parent, other, day);
                born.HasHome = parent.HasHome;   // no houses were followed through the past
                TownRegistry.Record(town, day, $"{parent.Name} and {other.Name} had a child, {Couples.FullName(born)}.", lasting: true);
            }

            if (year == fallsIn || year == last && ruin)
            {
                fell = Then();
                TownRegistry.Record(town, fell, "A winter came that the stores could not last.", lasting: true);
            }
            // The year is written up by whoever led it, even one they did not see out; the year still running is not yet
            if (leader != null && to == (year + 1) * length) town.Books.Add(Chronicle.Year(town, leader, year, length));
        }

        // The book of the year that ended yesterday is written: the next vote is today's
        town.LeaderYear = (int)Math.Floor(today / (double)length) + 1;
        Chronicle.Stock(town, rng, 3);
        var inOrder = town.History.OrderBy(h => h.TotalDays).ToList();
        town.History.Clear();
        town.History.AddRange(inOrder);
        return fell;
    }

    /// <summary>The end of a town that did not last: about half are buried there and the rest walked away.</summary>
    public static void Fall(TownData town, int day, Random rng)
    {
        foreach (var person in town.Npcs.ToList())
        {
            if (rng.NextDouble() < 0.5) TownRegistry.RemoveDead(town, person, day, "hunger");
            else
            {
                town.Npcs.Remove(person);
                town.Camped.Add(Couples.FullName(person));
            }
        }
        TownRegistry.Record(town, day, $"Nobody is left in {town.Name}.", lasting: true);
        town.LeaderId = "";
        town.Fallen = day == 0 ? -1 : day;   // 0 means it stands
    }
}
