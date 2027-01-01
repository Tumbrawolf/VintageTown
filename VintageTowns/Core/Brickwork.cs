using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>
/// Brick walls (decision 632), made the game's way: clay shaped into raw bricks and fired, lime ground and burnt to quicklime,
/// mortar of quicklime and sand, and eight bricks bedded in mortar making four blocks of brickwork.
/// </summary>
public static class Brickwork
{
    /// <summary>Fired brick colours and the block each builds: blue clay fires grey.</summary>
    public static readonly (string clay, string brick, string block)[] Kinds =
    {
        ("blue", "gray", "brickcourse-four-running-gray"), ("red", "red", "brickcourse-four-running-red"), ("fire", "fire", "claybricks-good-fire"),
    };

    public const int BricksEach = 8, BlocksEach = 4, BricksKept = 32, PerKiln = 24, PerPlace = 6;
    /// <summary>The most wall blocks the makings are got together for at a time.</summary>
    public const int Batch = 16;

    public static readonly string[] LimeStones = { "stone-limestone", "stone-chalk", "stone-whitemarble", "stone-greenmarble", "stone-redmarble" };

    public static bool IsBrick(string path) => path.StartsWith("brickcourse-") || path.StartsWith("claybricks-");

    /// <summary>Whether a wall block of this kind is one brickwork takes the place of.</summary>
    public static bool Replaces(string path) => path.StartsWith("planks-") || path.StartsWith("rammed-") || path.StartsWith("cobblestone-");

    /// <summary>What to make next for a wall with this many blocks left, given what is held; null when nothing can be made.</summary>
    public static string? NextOrder(IReadOnlyDictionary<string, int> held, int left, bool quern)
    {
        int H(string path) => held.GetValueOrDefault(path);
        int Any(string start) => held.Where(h => h.Key.StartsWith(start)).Sum(h => h.Value);
        int mortarWanted = Math.Max(1, Math.Min(left, Batch) / BlocksEach);

        var ready = Kinds.Where(k => H("burnedbrick-" + k.brick) >= BricksEach).Select(k => k.brick).FirstOrDefault();
        if (ready != null && H("mortar") >= 1) return "brickwork-" + ready;
        if (H("mortar") >= mortarWanted) return null;
        if (H("quicklime") >= 1) return Any("sand-") >= 1 ? "mortar" : null;
        if (H("lime") >= 4) return H("firewood") >= 1 ? "quicklime" : null;
        if (quern && LimeStones.Sum(H) >= 4) return "lime";
        return Any("seashell-") >= 2 ? "lime-shells" : null;
    }

    /// <summary>Whether lime is short, and whether sand is: what someone may have to go out for.</summary>
    public static (bool lime, bool sand) Short(IReadOnlyDictionary<string, int> held)
    {
        if (held.GetValueOrDefault("mortar") > 0) return (false, false);
        bool sand = !held.Any(h => h.Key.StartsWith("sand-") && h.Value > 0);
        bool lime = held.GetValueOrDefault("quicklime") == 0 && held.GetValueOrDefault("lime") < 4 && LimeStones.Sum(s => held.GetValueOrDefault(s)) < 4
            && held.Where(h => h.Key.StartsWith("seashell-")).Sum(h => h.Value) < 2;
        return (lime, sand);
    }
}
