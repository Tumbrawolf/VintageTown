using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>Where the towns of a new world go, and what they are called (decision 655). Pure rules.</summary>
public static class WorldTownPlan
{
    /// <summary>The first town stands this far from spawn, so that spawn is not in its square.</summary>
    public const int FromSpawn = 80;
    public const int MostScattered = 12, NearestApart = 600;

    private static readonly string[] Names =
    {
        "Alderford", "Brackenby", "Coldharbour", "Dunmere", "Eastwick", "Fernhollow", "Garthstead", "Hawkridge", "Ivelcombe", "Kettlewell",
        "Larkfield", "Marlpit", "Nettlebank", "Oxenholt", "Pennyfold", "Quarrendon", "Rushmoor", "Saltreach", "Thornby", "Underhay", "Wrenshaw", "Yarrowgate",
    };

    public record Spot(string Name, int X, int Z);

    /// <summary>
    /// The towns a new world is to have: one near spawn if wanted, and the scattered ones on two rings round it. The same world
    /// always gets the same places and names.
    /// </summary>
    public static List<Spot> Plan(int spawnX, int spawnZ, int seed, bool nearSpawn, int scattered, int distance)
    {
        var random = new Random(seed);
        var names = Names.OrderBy(_ => random.Next()).ToList();
        var spots = new List<Spot>();
        if (nearSpawn) spots.Add(new Spot(names[spots.Count], spawnX + FromSpawn, spawnZ));
        int many = Math.Clamp(scattered, 0, MostScattered);
        double turn = random.NextDouble() * Math.PI * 2, far = Math.Max(NearestApart, distance);
        for (int i = 0; i < many; i++)
        {
            double angle = turn + i * Math.PI * 2 / many, reach = far * (i % 2 == 0 ? 1 : 1.6);
            spots.Add(new Spot(names[spots.Count], spawnX + (int)(Math.Cos(angle) * reach), spawnZ + (int)(Math.Sin(angle) * reach)));
        }
        return spots;
    }
}
