using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// The town's pen animals (decision 623): how many of each it keeps, what comes by day, what is born and what is culled. The town
/// keeps the count itself, as the game's own breeding wants a player near. Pure rules.
/// </summary>
public static class Husbandry
{
    public const string Chicken = "chicken", Sheep = "sheep", Goat = "goat", Pig = "pig";

    /// <summary>One kind of animal: the most grown ones kept, days between young, days to grow, and grain eaten in a day.</summary>
    public record Kind(string Name, int Most, int BirthDays, int GrowDays, double Feed, double ColdestMean);

    public static readonly Kind[] Kinds =
    {
        new(Chicken, 5, 3, 5, 0.5, 5), new(Sheep, 3, 8, 7, 1, -10), new(Goat, 3, 8, 7, 1, -15), new(Pig, 3, 8, 7, 1.5, -5),
    };

    public static Kind Of(string name) => Kinds.First(k => k.Name == name);

    /// <summary>The chance each day that a young one is found and brought to a pen that is ready for it.</summary>
    public const double FindChance = 0.35;

    public static bool Grown(HerdAnimal a, double today) => today - a.Born >= Of(a.Kind).GrowDays;

    /// <summary>
    /// What to look for next: a female or male still missing from a breeding pair, among the kinds that can live where the mean
    /// temperature is <paramref name="mean"/>; the kind the town has least of first. Null when every pair is whole.
    /// </summary>
    public static (string kind, bool female)? Wanted(IReadOnlyList<HerdAnimal> herd, double mean) =>
        Kinds.Where(k => mean >= k.ColdestMean)
            .OrderBy(k => herd.Count(a => a.Kind == k.Name))
            .SelectMany(k => new[] { (kind: k.Name, female: true), (kind: k.Name, female: false) })
            .Where(w => !herd.Any(a => a.Kind == w.kind && a.Female == w.female))
            .Select(w => ((string, bool)?)w).FirstOrDefault();

    /// <summary>Whether a kind has a young one due: a grown pair, room for more, and long enough since its last.</summary>
    public static bool Due(IReadOnlyList<HerdAnimal> herd, Kind kind, double today, double lastBirth) =>
        today - lastBirth >= kind.BirthDays && herd.Count(a => a.Kind == kind.Name) <= kind.Most
        && herd.Any(a => a.Kind == kind.Name && a.Female && Grown(a, today)) && herd.Any(a => a.Kind == kind.Name && !a.Female && Grown(a, today));

    /// <summary>
    /// The grown animals to butcher: what is over the number kept, extra males first and then the oldest, never the last of either sex.
    /// </summary>
    public static List<HerdAnimal> Cull(IReadOnlyList<HerdAnimal> herd, double today)
    {
        var culled = new List<HerdAnimal>();
        foreach (var kind in Kinds)
        {
            var grown = herd.Where(a => a.Kind == kind.Name && Grown(a, today)).ToList();
            foreach (var a in grown.OrderBy(a => a.Female).ThenBy(a => a.Born))
            {
                if (grown.Count <= kind.Most) break;
                if (grown.Count(o => o.Female == a.Female) <= 1) continue;
                grown.Remove(a);
                culled.Add(a);
            }
        }
        return culled;
    }

    /// <summary>What a butchered animal gives, by item code and count.</summary>
    public static (string code, int count)[] Butchered(string kind) => kind switch
    {
        Chicken => new[] { ("game:poultry-raw", 3) },
        Pig => new[] { ("game:redmeat-raw", 14), ("game:fat", 4), ("game:hide-raw-medium", 1) },
        _ => new[] { ("game:redmeat-raw", 10), ("game:fat", 2), ("game:hide-raw-medium", 1) },
    };

    /// <summary>The game's creature for one of the herd, by its sex and whether it is grown.</summary>
    public static string Creature(string kind, bool female, bool grown)
    {
        string age = grown ? "adult" : "baby", sex = female ? "female" : "male";
        return kind switch
        {
            Chicken => grown ? female ? "chicken-hen" : "chicken-rooster" : female ? "chicken-henpoult" : "chicken-roosterpoult",
            Sheep => $"sheep-bighorn-{age}-{sex}",
            Goat => $"goat-sirohi-{age}-{sex}",
            _ => $"pig-eurasian-{age}-{sex}",
        };
    }

    /// <summary>A pit this much deeper than the ground round it holds its animals in.</summary>
    public const int PitDeep = 4;
    public const int PenSide = 5;

    /// <summary>Hay or grain the herd eats in a day.</summary>
    public static int Feed(IReadOnlyList<HerdAnimal> herd) => (int)Math.Ceiling(herd.Sum(a => Of(a.Kind).Feed));
}
