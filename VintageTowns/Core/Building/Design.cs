namespace VintageTowns.Core.Building;

/// <summary>
/// What sets one building apart from another: its outline, its doors and where its beds go. Walls, gables, thatch roof and floor follow
/// from those by the same rules (WallPlan, RoofPlan, FloorPlan). <c>Across</c> is the side that the ridge spans, <c>Along</c> the side
/// the door is in and the ridge runs.
/// </summary>
public record Design(string Key, string Name, int Across, int Along, int Doors, int[] BedsAlong)
{
    /// <summary>The long house for the whole town: 7 by 13, a door in each long side, 8 beds.</summary>
    public static readonly Design Longhouse = new("longhouse", "longhouse", 7, 13, 2, new[] { 2, 4, 8, 10 });
    /// <summary>A hut for a family: 5 by 5 inside, one door, 4 beds (BUILDER.md section 2).</summary>
    public static readonly Design Hut = new("hut", "hut", 7, 7, 1, new[] { 1, 5 });

    /// <summary>The food building that stands over the cellar (decision 427): the cellar's outline, one door, no beds.</summary>
    public static readonly Design Food = new("food", "food building", Cellar.Outline, Cellar.Outline, 1, System.Array.Empty<int>());

    /// <summary>A shed for general goods (decision 429): a hut's outline, no beds.</summary>
    public static readonly Design Shed = new("shed", "storage shed", 7, 7, 1, System.Array.Empty<int>());

    /// <summary>The potter's workshop (decision 520): a hut's outline, no beds. Its pit kilns are dug beside it.</summary>
    public static readonly Design Workshop = new("workshop", "potter's workshop", 7, 7, 1, System.Array.Empty<int>());

    public static Design Of(string key) => key == Workshop.Key ? Workshop : key == Hut.Key ? Hut : key == Food.Key ? Food : key == Shed.Key ? Shed : Longhouse;

    /// <summary>A bed against each long side at every place along.</summary>
    public int Beds => BedsAlong.Length * 2;
    public int Slopes => Across / 2 * 2 * Along;
    public int Ridges => Along;

    public int GableBlocks
    {
        get
        {
            int blocks = 0;
            for (int k = 1; k <= Across / 2; k++) blocks += 2 * (Across - 2 * k);
            return blocks;
        }
    }

    public int WallBlocks => (2 * (Across + Along) - 4) * WallPlan.Height - Doors * WallPlan.DoorHeight + GableBlocks;
}
