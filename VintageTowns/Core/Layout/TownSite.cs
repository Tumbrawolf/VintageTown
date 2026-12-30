using System;

namespace VintageTowns.Core.Layout;

/// <summary>Picks the best ground for a new town near a point (decision 532): flat, dry, soil, nobody else's blocks, trees within a woodcutter's reach (decision 533), not far off.</summary>
public static class TownSite
{
    /// <summary>How far from the point is looked, and how much land round a spot is judged.</summary>
    public const int Reach = 96, Around = 32;
    /// <summary>How far trees are looked for round a spot, where the town would start, and how many sampled tree columns are plenty.</summary>
    public const int Timber = 96, TimberFrom = 40, TimberWanted = 40;
    private const int Step = 8, Half = LayoutPlanner.SquareSize / 2;

    /// <summary>The middle of the best spot; null when nowhere near is fit.</summary>
    public static (int x, int z)? Best(LandMap map, int px, int pz)
    {
        (int x, int z)? best = null;
        double bestScore = double.MaxValue;
        for (int z = pz - Reach; z <= pz + Reach; z += Step)
            for (int x = px - Reach; x <= px + Reach; x += Step)
            {
                var square = map.Fit(x - Half, z - Half, LayoutPlanner.SquareSize, LayoutPlanner.SquareSize);
                if (!square.AllKnown || square.Built > 0 || square.Ruins > 0 || square.Wet > 25) continue;
                var round = map.Fit(x - Around, z - Around, Around * 2 + 1, Around * 2 + 1);
                if (!round.AllKnown) continue;
                int hard = 0;
                for (int dz = -Half; dz <= Half; dz++)
                    for (int dx = -Half; dx <= Half; dx++)
                        if (map.At(x + dx, z + dz).Ground != Ground.Soil) hard++;
                double far = Math.Sqrt((double)(x - px) * (x - px) + (double)(z - pz) * (z - pz));
                double score = square.LevelCost * 3 + round.LevelCost + square.Wet * 8 + round.Wet * 2 + round.Deep * 6
                               + square.Trees + round.Trees * 0.2 + round.Built * 20 + hard * 3 + far * 3;
                score += Math.Max(0, TimberWanted - TreesInReach(map, x, z)) * 15;
                if (score < bestScore) { bestScore = score; best = (x, z); }
            }
        return best;
    }

    /// <summary>Tree columns outside the middle of town but within a woodcutter's walk, every fourth one looked at.</summary>
    private static int TreesInReach(LandMap map, int x, int z)
    {
        int trees = 0;
        for (int dz = -Timber; dz <= Timber; dz += 4)
            for (int dx = -Timber; dx <= Timber; dx += 4)
            {
                int d2 = dx * dx + dz * dz;
                if (d2 < TimberFrom * TimberFrom || d2 > Timber * Timber) continue;
                var c = map.At(x + dx, z + dz);
                if (c.Known && (c.Cover & Cover.Tree) != 0) trees++;
            }
        return trees;
    }
}
