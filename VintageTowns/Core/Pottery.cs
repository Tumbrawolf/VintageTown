namespace VintageTowns.Core;

/// <summary>What the town's potter keeps in stock (decision 515). Pure rules.</summary>
public static class Pottery
{
    /// <summary>Four jugs carry water for one source; twice that lets two people work.</summary>
    public const int Jugs = 8, Vessels = 6, ClayWanted = 96;
    private static readonly string[] Clays = { "blue", "red", "fire" };

    /// <summary>Pots one pit kiln holds, and the fuel it takes, as the game has it.</summary>
    public const int JugsPerKiln = 4, KilnGrass = 10, KilnSticks = 8, JugFirewood = 4, VesselFirewood = 8, Kilns = 2;

    /// <summary>A household thing of clay (decision 595): what the raw and fired ones are called, how many are kept and fired at once.</summary>
    public record Ware(string Id, string Raw, string Fired, int Keep, int PerKiln);

    public static Ware[] Wares(int people, bool tiles = false, bool bricks = false) => new[]
    {
        new Ware("bowl", "game:bowl-*-raw", "game:bowl-*-fired", people, 4),
        new Ware("crock", "game:crock-*-raw", "game:crock-*-fired", 6, 4),
        new Ware("can", "game:wateringcan-*-raw", "game:wateringcan-*-fired", 2, 1),
        new Ware("lamp", "game:oillamp-genie-*-raw", "game:oillamp-genie-*-fired", 6, 4),
        new Ware("shingle", "game:shingle-raw-*", "game:shingle-burned-*", tiles ? Tiles.Shingles : 0, Tiles.PerKiln),
        new Ware("brick", "game:rawbrick-*", "game:burnedbrick-*", bricks ? Brickwork.BricksKept : 0, Brickwork.PerKiln),
    };

    public static Crafting.Recipe WareLoad(Ware ware, int count) => new("kiln", $"kiln of {count} {ware.Id}(s)", "item:game:firewood", 1, new[]
    {
        Crafting.Ingredient.Of(count, ware.Raw), Crafting.Ingredient.Of(KilnGrass, "game:drygrass"),
        Crafting.Ingredient.Of(KilnSticks, "game:stick"), Crafting.Ingredient.Of(JugFirewood, "game:firewood"),
    });

    /// <summary>What goes into a kiln: the raw pots and their fuel, in the shape of a recipe so it is fetched the same way.</summary>
    public static Crafting.Recipe Load(bool vessel, int pots, bool cooking = false) => new("kiln",
        vessel ? "kiln of one storage vessel" : cooking ? $"kiln of {pots} cooking pot(s)" : $"kiln of {pots} jug(s)", "item:game:firewood", 1, new[]
    {
        Crafting.Ingredient.Of(vessel ? 1 : pots, vessel ? "game:storagevessel-*-raw" : cooking ? "game:claypot-*-raw" : "game:jug-*-raw"),
        Crafting.Ingredient.Of(KilnGrass, "game:drygrass"), Crafting.Ingredient.Of(KilnSticks, "game:stick"),
        Crafting.Ingredient.Of(vessel ? VesselFirewood : JugFirewood, "game:firewood"),
    });

    /// <summary>A kiln for one raw crucible or mould, given by its code path.</summary>
    public static Crafting.Recipe SmithLoad(string path) => new("kiln", "kiln of the smith's ware", "item:game:firewood", 1, new[]
    {
        Crafting.Ingredient.Of(1, "game:" + path), Crafting.Ingredient.Of(KilnGrass, "game:drygrass"),
        Crafting.Ingredient.Of(KilnSticks, "game:stick"), Crafting.Ingredient.Of(JugFirewood, "game:firewood"),
    });

    /// <summary>A kiln of jugs waits until it is full, unless no more can be shaped.</summary>
    public static Crafting.Recipe? NextLoad(int jugs, int rawJugs, int vessels, int rawVessels, bool canShapeJug,
        int pots = Cooking.PotsWanted, int rawPots = 0, bool canShapePot = false) =>
        // Something to cook in comes first (decision 556)
        pots < Cooking.PotsWanted && rawPots > 0 && (pots + rawPots >= Cooking.PotsWanted || !canShapePot) ? Load(false, System.Math.Min(rawPots, JugsPerKiln), true)
        : jugs < Jugs && rawJugs > 0 && (rawJugs >= JugsPerKiln || !canShapeJug) ? Load(false, System.Math.Min(rawJugs, JugsPerKiln))
        : vessels < Vessels && rawVessels > 0 ? Load(true, 1) : null;

    /// <summary>Clay is dug while there is a potter to use it and the stock is short (decision 596).</summary>
    public static bool WantsClay(Data.TownData town, int stored) => stored < ClayWanted && System.Linq.Enumerable.Any(town.Npcs, n => n.Job == Jobs.Potter);

    /// <summary>A block of clay is taken only where it stands no lower than the ground round it, so no hole is more than a step deep.</summary>
    public static bool Diggable(int y, params int[] round) => System.Linq.Enumerable.All(round, h => y >= h);

    /// <summary>Every digger but the first puts fetching clay ahead of the town's road work.</summary>
    public static bool PutsClayFirst(Data.TownData town, Data.NpcData npc)
    {
        var diggers = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(
            System.Linq.Enumerable.Where(town.Npcs, n => n.Job == Jobs.Digger), n => n.Id, System.StringComparer.Ordinal));
        return diggers.FindIndex(n => n.Id == npc.Id) > 0;
    }

    /// <summary>The recipes worth trying now, first choice first.</summary>
    public static System.Collections.Generic.IEnumerable<string> Wanted(int jugs, int vessels, int pots = Cooking.PotsWanted)
    {
        if (pots < Cooking.PotsWanted) foreach (var c in Clays) yield return "pot-" + c;
        if (jugs < Jugs) foreach (var c in Clays) yield return "jug-" + c;
        if (vessels < Vessels) foreach (var c in Clays) yield return "vessel-" + c;
    }
}
