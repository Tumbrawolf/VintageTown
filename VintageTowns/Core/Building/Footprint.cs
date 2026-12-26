using VintageTowns.Core.Layout;

namespace VintageTowns.Core.Building;

/// <summary>
/// Where a building stands on its site (decision 408). The longhouse is 7 wide and 13 long (what the parts list builds: walls 3 high
/// round that outline), in the middle of the civic site, with its long side and door towards the way the site faces. Provisional until
/// the design is written (decision 374).
/// </summary>
public static class Footprint
{
    public const int LonghouseWidth = 7, LonghouseLength = 13;

    public static Rect Longhouse(Rect site, Facing faces) => Place(Design.Longhouse, site, faces);

    /// <summary>A design in the middle of a site or lot, its door side towards the way it faces.</summary>
    public static Rect Place(Design design, Rect site, Facing faces)
    {
        bool alongX = faces is Facing.North or Facing.South;     // the long side looks north or south, so it runs east to west
        int w = alongX ? design.Along : design.Across, d = alongX ? design.Across : design.Along;
        return new Rect(site.X + (site.Width - w) / 2, site.Z + (site.Depth - d) / 2, w, d);
    }

    /// <summary>Where the stakes stand: one block out from each corner, so they are never where a wall goes.</summary>
    public static (int x, int z)[] StakeSpots(Rect r) => new[] { (r.X - 1, r.Z - 1), (r.MaxX + 1, r.Z - 1), (r.X - 1, r.MaxZ + 1), (r.MaxX + 1, r.MaxZ + 1) };

    public static (int x, int z)[] Corners(Rect r) => new[] { (r.X, r.Z), (r.MaxX, r.Z), (r.X, r.MaxZ), (r.MaxX, r.MaxZ) };
}
