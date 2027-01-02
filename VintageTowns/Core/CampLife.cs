using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// How a camp of leavers lives (decisions 720 to 723): it forages and hunts, eats what it has, grows no bigger of itself, rests
/// once it is getting by while nobody is near, and asks a town to take its people in over the winter.
/// </summary>
public static class CampLife
{
    public const string Meat = "game:redmeat-cooked", Berries = "game:fruit-blueberry", Turnips = "game:vegetable-turnip";
    public const double EnoughDays = Births.FoodDaysWanted, MostDays = 12;
    /// <summary>Outcasts ration: they eat half as much as others, so their food goes twice as far (decision 726).</summary>
    public const double Ration = 0.5;
    /// <summary>What spoils soonest is eaten first; the worth of a piece is about what it fills.</summary>
    public static readonly (string code, int worth)[] Foods = { (Berries, 80), (Turnips, 100), (Meat, 250) };

    public static double FoodDays(OutcastCampData camp, double perDay) => camp.People.Count == 0 ? 0
        : Foods.Sum(f => (double)camp.Stores.GetValueOrDefault(f.code) * f.worth) / (camp.People.Count * perDay * Ration);

    /// <summary>Some days of food put by and its plots long enough sown: it can be left to itself.</summary>
    public static bool Settled(OutcastCampData camp, double perDay) => camp.Lived >= 2 && FoodDays(camp, perDay) >= EnoughDays;

    /// <summary>One day: food is brought in, up to what the camp can keep, and eaten.</summary>
    public static void Pass(OutcastCampData camp, bool winter, double perDay)
    {
        int mouths = camp.People.Count;
        if (mouths == 0) return;
        void Add(string code, int n) => camp.Stores[code] = camp.Stores.GetValueOrDefault(code) + n;
        if (FoodDays(camp, perDay) < MostDays)
        {
            // In winter there is only the hunting, and half as much of it
            Add(Meat, mouths * (winter ? 1 : 2));
            if (!winter) Add(Berries, mouths * 3);
        }
        double need = mouths * perDay * Ration;
        foreach (var (code, worth) in Foods)
        {
            if (need <= 0) break;
            int eaten = Math.Min(camp.Stores.GetValueOrDefault(code), (int)Math.Ceiling(need / worth));
            if (eaten <= 0) continue;
            camp.Stores[code] -= eaten;
            need -= (double)eaten * worth;
        }
        camp.Lived++;
    }

    /// <summary>Brings a camp up to today; with nobody near it stops as soon as it is getting by.</summary>
    public static void Live(OutcastCampData camp, int today, bool near, bool winter, double perDay)
    {
        if (camp.Day == 0 || camp.Day > today) camp.Day = today - 1;
        if (today - camp.Day > 30) camp.Day = today - 30;
        while (camp.Day < today)
        {
            if (!near && Settled(camp, perDay)) { camp.Day = today; return; }
            Pass(camp, winter, perDay);
            camp.Day++;
        }
    }

    /// <summary>What is in the vessel now: anything taken or spoiled is gone, anything put in is theirs.</summary>
    public static void Counted(OutcastCampData camp, string code, int have)
    {
        camp.Stores[code] = Math.Max(0, camp.Stores.GetValueOrDefault(code) + have - camp.Shown.GetValueOrDefault(code));
        camp.Shown[code] = have;
    }

    public static int FreeBeds(TownData town) =>
        town.Beds.Count(bed => !Households.Reserved(town, bed) && !town.Npcs.Any(n => n.HasBed && n.Bed.Equals(bed)));

    /// <summary>Days of winter still to be got through: three months at most, less as it wears on.</summary>
    public static double WinterDays(double dayOfYear, int daysPerMonth, bool south)
    {
        double year = daysPerMonth * 12, end = daysPerMonth * (south ? 8 : 2);
        return Math.Min(daysPerMonth * 3, ((end - dayOfYear) % year + year) % year);
    }

    /// <summary>
    /// Whether a town has a bed to spare in its longhouse and food stored to see itself and one more through the rest of the
    /// winter (decision 726).
    /// </summary>
    public static bool CanShelter(TownData town, double winterDays) =>
        town.Fallen == 0 && town.Npcs.Count > 0 && FreeBeds(town) > 0
        && town.FoodDaysNow * town.Mouths >= Math.Max(winterDays, EnoughDays) * (town.Mouths + Ration);

    /// <summary>One of the camp is taken into a town as a guest until spring.</summary>
    public static NpcData Shelter(TownData host, TownData home, CamperData camper)
    {
        var npc = camper.Person ?? new NpcData { Id = camper.Id, Gender = camper.Gender, Child = camper.Child };
        if (camper.Person == null)
        {
            int space = camper.Name.IndexOf(' ');
            npc.Name = space < 0 ? camper.Name : camper.Name[..space];
            npc.Family = space < 0 ? "" : camper.Name[(space + 1)..];
        }
        npc.Guest = home.Id;
        npc.Outsider = camper.Outsider;
        npc.Job = Jobs.None;
        npc.DaysShort = 0;
        npc.HasBed = npc.HasHome = npc.HasOwnChest = false;
        home.Outcasts!.People.Remove(camper);
        home.Camped.Remove(camper.Name);
        // What is stored now has to go round one more, so the next is judged on that
        if (host.Mouths > 0) host.FoodDaysNow = host.FoodDaysNow * host.Mouths / (host.Mouths + Ration);
        host.Npcs.Add(npc);
        TownRegistry.AssignBeds(host);
        return npc;
    }

    /// <summary>A guest goes back out to the camp they came from.</summary>
    public static void Return(TownData host, TownData home, NpcData npc)
    {
        host.Npcs.Remove(npc);
        npc.Guest = "";
        npc.HasBed = npc.HasHome = npc.HasOwnChest = false;
        npc.Job = Jobs.None;
        Leavers.Join(home, npc, npc.Outsider);
    }
}
