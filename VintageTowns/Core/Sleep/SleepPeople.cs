using System;
using System.Collections.Generic;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Sleep;

/// <summary>The server's settings a sleeping town's people go by.</summary>
public sealed record PeopleRules(bool Families, double CoupleChance, double ChildChance, double GrowDays, double NewcomerGapDays, int MaxPopulation);

/// <summary>
/// One day of a sleeping town's people (decision 673): children are born, couples pair and newcomers come in, by the same rules as
/// awake. Growing up needs no step here: it goes by a child's age.
/// </summary>
public static class SleepPeople
{
    /// <summary>
    /// <paramref name="hungry"/> is the share of mouths that went unfed the day before; <paramref name="newPerson"/> adds a person
    /// to the town and gives them back. Returns what is worth telling, already written in the town's history.
    /// </summary>
    public static List<string> Day(TownData town, int day, double foodDays, double hungry, PeopleRules rules, Random rng, Func<NpcData> newPerson)
    {
        var news = new List<string>();
        void Tell(string line)
        {
            TownRegistry.Record(town, day, line, lasting: true);
            news.Add(line);
        }
        bool Room() => rules.MaxPopulation <= 0 || town.Npcs.Count < rules.MaxPopulation;

        foreach (var person in town.Npcs) person.DaysShort = hungry > 0 ? person.DaysShort + 1 : 0;
        town.FoodDaysNow = foodDays;

        if (rules.Families)
        {
            if (Room() && Births.Due(town, day, rules.ChildChance, rules.GrowDays, foodDays, rng.NextDouble, rng.Next) is { } couple)
            {
                var child = newPerson();
                Births.Adopt(child, couple.a, couple.b, day);
                TownRegistry.AssignBeds(town);
                Tell($"{couple.a.Name} and {couple.b.Name} {(couple.a.Gender != couple.b.Gender ? "had" : "took in")} a child, {child.Name} {child.Family}.");
            }
            if (Couples.Pair(town, day, rules.CoupleChance, rng.NextDouble, rng.Next) is { } pair)
            {
                Tell($"{pair.a.Name} and {pair.b.Name} became a couple, the {pair.a.Family} family.");
                TownRegistry.AssignBeds(town);
            }
        }
        if (rules.NewcomerGapDays > 0 && Room() && Newcomers.Arrive(town, day, rules.NewcomerGapDays, rng.NextDouble()))
            Tell($"{newPerson().Name} came to {town.Name} and stayed.");
        return news;
    }
}
