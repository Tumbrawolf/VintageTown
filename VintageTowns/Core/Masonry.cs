using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>
/// Stone walls (decision 631): where a town has no planks and no soil for rammed earth, it builds in cobblestone, made the game's
/// way from eight loose stones and a lump of clay. No pickaxe is needed.
/// </summary>
public static class Masonry
{
    /// <summary>The rocks the game makes cobblestone of.</summary>
    public static readonly string[] Rocks =
    {
        "andesite", "chalk", "chert", "conglomerate", "limestone", "claystone", "granite", "sandstone", "shale", "basalt",
        "peridotite", "phyllite", "slate", "bauxite", "suevite", "whitemarble", "greenmarble", "redmarble", "kimberlite",
    };

    public const int StonesEach = 8, ClayEach = 1, BlocksEach = 2;

    /// <summary>The rock there is most of, if there is enough of any to make cobblestone.</summary>
    public static string? RockFor(IReadOnlyDictionary<string, int> held) =>
        Rocks.Select(r => (rock: r, count: held.GetValueOrDefault("game:stone-" + r))).Where(r => r.count >= StonesEach)
            .OrderByDescending(r => r.count).Select(r => r.rock).FirstOrDefault();
}
