using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// Those who leave a town and have no other to go to feed the outcast camps (decisions 629, 687, 692): harmless for now, some of
/// them rough folk.
/// </summary>
public static class Leavers
{
    public const int Most = 8, Nearest = 150, Furthest = 300;
    /// <summary>What marks an entity as one of a town's leavers, living at its camp.</summary>
    public const string Prefix = "camp:";

    private static uint Hash(string text)
    {
        uint hash = 2166136261;
        foreach (char c in text) hash = (hash ^ c) * 16777619;
        return hash ^ (hash >> 15);
    }

    public static bool Rough(string id) => Hash(id) % 4 == 0;

    /// <summary>A place out from the town, the same each time for the same town; another turn gives another.</summary>
    public static (int x, int z) Spot(TownData town, int turn = 0)
    {
        uint hash = Hash(town.Id);
        double angle = hash % 628 / 100.0 + turn;
        int reach = Nearest + (int)(hash / 628 % (Furthest - Nearest));
        return (town.Center.X + (int)Math.Round(Math.Cos(angle) * reach), town.Center.Z + (int)Math.Round(Math.Sin(angle) * reach));
    }

    /// <summary>Noted by name, and given a place at the town's outcast camp if there is room; a town without one gets one.</summary>
    public static void Join(TownData town, NpcData npc, bool outsider = false, double foodDays = 0)
    {
        string name = Couples.FullName(npc);
        town.Camped.Add(name);
        if (town.Outcasts == null)
        {
            var (x, z) = Spot(town);
            town.Outcasts = new OutcastCampData { X = x, Z = z };
            town.OutcastsRolled = true;
        }
        // What they carried with them goes into the camp's stores
        if (foodDays > 0)
            town.Outcasts.Stores[CampLife.Meat] = town.Outcasts.Stores.GetValueOrDefault(CampLife.Meat) + (int)Math.Round(foodDays * 2);
        if (town.Outcasts.People.Count < Most)
            town.Outcasts.People.Add(new CamperData
            {
                Id = npc.Id, Name = name, Gender = npc.Gender, Child = npc.Child, Rough = !npc.Child && Rough(npc.Id), Outsider = outsider, Person = npc,
            });
    }

    /// <summary>Drops from the camp anyone no longer counted out there, such as one who went back to settle.</summary>
    public static void Sync(TownData town)
    {
        if (town.Outcasts is not { } camp) return;
        var left = town.Camped.ToList();
        camp.People.RemoveAll(p => !left.Remove(p.Name));
    }

    /// <summary>What one of them says when spoken to.</summary>
    public static string Says(CamperData camper, string town)
    {
        string[] plain =
        {
            $"We came from {town}. The stores ran out.",
            $"There was nothing left to eat at {town}. We could not stay.",
            $"I still think about {town}. Who is there now?",
            "It is a roof we miss most, and then bread.",
        };
        string[] rough =
        {
            "Keep to your own side of the fire.",
            $"{town} did nothing for us. Nor will you, I expect.",
            "What are you looking at?",
        };
        var lines = camper.Rough ? rough : plain;
        return lines[Hash(camper.Id) % lines.Length];
    }
}
