namespace VintageTowns.Core.Building;

/// <summary>
/// What sets one building apart from another: its outline, its doors and where its beds go. Walls, gables, thatch roof and floor follow
/// from those by the same rules (WallPlan, RoofPlan, FloorPlan). <c>Across</c> is the side that the ridge spans, <c>Along</c> the side
/// the door is in and the ridge runs.
/// </summary>
public record Design(string Key, string Name, int Across, int Along, int Doors, int[] BedsAlong, int Yard = 0, bool Covered = false)
{
    /// <summary>The long house for the whole town: 7 by 13, a door in each long side, 8 beds.</summary>
    public static readonly Design Longhouse = new("longhouse", "longhouse", 7, 13, 2, new[] { 2, 4, 8, 10 });
    /// <summary>A hut for a family: 5 by 5 inside, one door, 4 beds (BUILDER.md section 2).</summary>
    public static readonly Design Hut = new("hut", "hut", 7, 7, 1, new[] { 1, 5 });

    /// <summary>The hut the town builds on a lot a member has bought: a family hut's shape, with two beds that are theirs.</summary>
    public static readonly Design MemberHut = new("memberhut", "member's hut", 7, 7, 1, new[] { 1 });

    /// <summary>The food building that stands over the cellar (decision 427): the cellar's outline, one door, no beds.</summary>
    public static readonly Design Food = new("food", "food building", Cellar.Outline, Cellar.Outline + 4, 1, System.Array.Empty<int>());   // and the kitchen (615)

    /// <summary>A shed for general goods (decision 429): a hut's outline, no beds.</summary>
    public static readonly Design Shed = new("shed", "storage shed", 7, 7, 1, System.Array.Empty<int>());

    /// <summary>The potter's workshop (decision 520): a hut's outline, no beds. Its pit kilns are dug beside it.</summary>
    public static readonly Design Workshop = new("workshop", "potter's workshop", 7, 7, 1, System.Array.Empty<int>());

    /// <summary>The library (decision 708): a small building of its own for the town's shelf.</summary>
    public static readonly Design Library = new("library", "library", 7, 7, 1, System.Array.Empty<int>());

    // The work buildings (decision 615): each stands beside its work on a plot of its own, with a square yard if it has one
    public static readonly Design Farmhouse = new("farmhouse", "farmhouse", 7, 11, 1, new[] { 1, 3 }, 7);
    public static readonly Design MinersHut = new("minershut", "miners' hut", 7, 7, 1, new[] { 1, 5 });
    public static readonly Design Guardhouse = new("guardhouse", "guardhouse", 7, 11, 1, new[] { 1, 3, 7 });
    public static readonly Design CraftHouse = new("crafthouse", "craft workshop", 7, 11, 1, System.Array.Empty<int>());
    public static readonly Design Smithy = new("smithy", "smithy", 7, 9, 1, System.Array.Empty<int>(), 7, true);
    public static readonly Design Lumberyard = new("lumberyard", "lumberyard", 7, 9, 1, System.Array.Empty<int>(), 9);

    public static readonly Design[] Works = { Farmhouse, MinersHut, Guardhouse, CraftHouse, Smithy, Lumberyard };
    public bool IsWork => System.Array.Exists(Works, w => w.Key == Key);

    public static Design Of(string key) => key == MemberHut.Key ? MemberHut : key == Workshop.Key ? Workshop : key == Library.Key ? Library : key == Hut.Key ? Hut : key == Food.Key ? Food : key == Shed.Key ? Shed
        : System.Array.Find(Works, w => w.Key == key) ?? Longhouse;

    /// <summary>A bed against each long side at every place along.</summary>
    public int Beds => BedsAlong.Length * 2;
    public int Slopes => Across / 2 * 2 * Along + (Covered ? Yard / 2 * 2 * Yard : 0);
    public int Ridges => Along + (Covered ? Yard : 0);

    public int GableBlocks
    {
        get
        {
            int blocks = 0;
            for (int k = 1; k <= Across / 2; k++) blocks += 2 * (Across - 2 * k);
            return blocks;
        }
    }

    public int WallBlocks => (2 * (Across + Along) - 4) * WallPlan.Height - Doors * WallPlan.DoorHeight + GableBlocks + (Covered ? 4 * WallPlan.Height : 0);   // and the posts
}
