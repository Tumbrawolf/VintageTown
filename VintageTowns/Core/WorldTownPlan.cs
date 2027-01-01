using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>Where the towns of a new world go, and what they are called (decision 655). Pure rules.</summary>
public static class WorldTownPlan
{
    /// <summary>The first town stands this far from spawn, so that spawn is not in its square.</summary>
    public const int FromSpawn = 80;
    public const int MostScattered = 12, NearestApart = 600, Fresh = 0, Partly = 1, Full = 2;

    private static readonly string[] Names =
    {
        "Alderford", "Brackenby", "Coldharbour", "Dunmere", "Eastwick", "Fernhollow", "Garthstead", "Hawkridge", "Ivelcombe", "Kettlewell",
        "Larkfield", "Marlpit", "Nettlebank", "Oxenholt", "Pennyfold", "Quarrendon", "Rushmoor", "Saltreach", "Thornby", "Underhay", "Wrenshaw", "Yarrowgate",
    };

    public record Spot(string Name, int X, int Z, int Built = Fresh, int Tries = 0);

    /// <summary>How many other places a town is tried in when the land at one will not feed it.</summary>
    public const int MostTries = 3;

    /// <summary>The next place to try for a town that found no land: round a little and further out, still clear of the others.</summary>
    public static Spot Again(Spot spot, int spawnX, int spawnZ, IReadOnlyList<(int x, int z)> others, int spacing)
    {
        double angle = Math.Atan2(spot.Z - spawnZ, spot.X - spawnX) + 0.5, reach = Apart(spawnX, spawnZ, spot.X, spot.Z) + 800;
        double apart = Math.Max(NearestApart, spacing) * 1.2;
        while (true)
        {
            int x = spawnX + (int)(Math.Cos(angle) * reach), z = spawnZ + (int)(Math.Sin(angle) * reach);
            if (others.All(o => Apart(o.x, o.z, x, z) >= apart)) return spot with { X = x, Z = z, Tries = spot.Tries + 1 };
            reach += 250;
        }
    }

    /// <summary>
    /// The towns a new world is to have: one near spawn if wanted, and the scattered ones spiralling out round it, no two nearer
    /// than the spacing with room to spare for the search to shift them. Further out, more start partly or fully built
    /// (decision 657). The same world always gets the same places and names.
    /// </summary>
    public static List<Spot> Plan(int spawnX, int spawnZ, int seed, bool nearSpawn, int scattered, int spacing, double builtChance = 0, int builtFar = 8000)
    {
        var random = new Random(seed);
        var names = Names.OrderBy(_ => random.Next()).ToList();
        var spots = new List<Spot>();
        if (nearSpawn) spots.Add(new Spot(names[spots.Count], spawnX + FromSpawn, spawnZ));
        double turn = random.NextDouble() * Math.PI * 2, apart = Math.Max(NearestApart, spacing) * 1.2;
        for (int i = 0; i < Math.Clamp(scattered, 0, MostScattered); i++)
        {
            double angle = turn + i * 2.39996, reach = apart;   // the golden angle, so they do not line up
            int x, z;
            while (true)
            {
                x = spawnX + (int)(Math.Cos(angle) * reach);
                z = spawnZ + (int)(Math.Sin(angle) * reach);
                if (spots.All(o => Apart(o.X, o.Z, x, z) >= apart)) break;
                reach += 250;
            }
            spots.Add(new Spot(names[spots.Count], x, z, Level(reach, builtChance, builtFar, random.NextDouble(), random.NextDouble())));
        }
        return spots;
    }

    public static double Apart(int x1, int z1, int x2, int z2) => Math.Sqrt((double)(x1 - x2) * (x1 - x2) + (double)(z1 - z2) * (z1 - z2));

    /// <summary>
    /// How built a town that far from spawn starts: the odds of being built at all rise to the chance given at the far distance,
    /// and with them the share of those that are fully built. The two rolls are from 0 to 1.
    /// </summary>
    public static int Level(double fromSpawn, double chance, int far, double built, double whole)
    {
        double along = Math.Clamp((fromSpawn - 1000) / Math.Max(1, far - 1000), 0, 1);
        return built >= chance * along ? Fresh : whole < 0.6 * along ? Full : Partly;
    }
}
