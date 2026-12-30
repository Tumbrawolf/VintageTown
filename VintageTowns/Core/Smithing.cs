using System;

namespace VintageTowns.Core;

/// <summary>The town's copper work (decision 578): surface nuggets to a pick, then the other tools. Pure rules.</summary>
public static class Smithing
{
    /// <summary>The tools a town casts, one of each, the pick first since it is what opens the mine and the hammer what crushes its ore.</summary>
    public static readonly string[] Kinds = { "pickaxe", "hammer", "axe", "shovel", "hoe" };

    /// <summary>Twenty nuggets are one tool head's metal.</summary>
    public const int Nuggets = 20;

    /// <summary>Charcoal put on for one melt, the least worth starting with, and what is kept in store.</summary>
    public const int FuelPerMelt = 8, FuelLeast = 4, CharcoalWanted = 16;

    /// <summary>A charcoal pit holds two piles of firewood, under a fifth piece of work: the game's pit, built like a firepit on them.</summary>
    public const int PitPiles = 2, PileFirewood = 32, PitTopFirewood = 4;

    /// <summary>All the firewood one burn takes.</summary>
    public const int PitFirewood = PitPiles * PileFirewood + PitTopFirewood;

    /// <summary>Game hours after which a pit still burning is given up on.</summary>
    public const int PitGiveUpHours = 72;

    public static bool IsNugget(string path) => path is "nugget-nativecopper" or "nugget-malachite";

    /// <summary>The first tool the town has none of, neither made nor cast; null when it has them all.</summary>
    public static string? NextTool(Func<string, bool> has)
    {
        foreach (var kind in Kinds)
            if (!has(kind + "-copper") && !has(kind + "head-copper")) return kind;
        return null;
    }
}
