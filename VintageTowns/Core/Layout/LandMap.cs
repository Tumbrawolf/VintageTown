using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Layout;

/// <summary>What the ground is made of at the surface.</summary>
public enum Ground : byte { Unknown, Soil, Stone, Sand, Gravel, Clay, Snow, Other }

/// <summary>What stands on the ground and would have to be cleared, or left alone.</summary>
[Flags]
public enum Cover : byte
{
    None = 0,
    Tree = 1,     // trunks and leaves: clearable
    Plant = 2,    // tall grass, flowers, bushes: clearable
    Rubble = 4,   // loose stones and sticks: clearable
    Built = 8,    // blocks someone built: left alone
    Ruin = 16,    // ancient ruins: left alone (decision 300)
}

/// <summary>One column of the land: where the ground is, what it is, what stands on it, how deep the water over it is.</summary>
public struct Column
{
    public bool Known;
    /// <summary>Height of the top ground block (the bed, under water). People stand one block above it.</summary>
    public int Height;
    public Ground Ground;
    public int WaterDepth;
    public Cover Cover;
    /// <summary>How many blocks from the top down a shovel can take, as far as was looked.</summary>
    public int SoilDepth;

    public bool Wet => WaterDepth > 0;
}

/// <summary>Where the map reads the land from: the game, or a made-up land in a test.</summary>
public interface ILandSource
{
    Column Sample(int x, int z);
}

/// <summary>How well a rectangle of land suits a building, a road or the square.</summary>
public struct SiteFit
{
    public int X, Z, Width, Depth;
    public bool AllKnown;
    public int MinHeight, MaxHeight;
    public int Level;            // the height the site would be levelled to (the middle value)
    public int LevelCost;        // blocks to dig or fill to get there
    public int Wet, Deep, Trees, Plants, Rubble, Built, Ruins;
    /// <summary>Columns of a small shallow pond that would be filled, and the blocks of soil that takes (already part of LevelCost).</summary>
    public int Filled, FillBlocks;

    public int Range => MaxHeight - MinHeight;
    public int Cells => Width * Depth;
    public int Clearing => Trees + Plants + Rubble;
    /// <summary>Work to clear it: a tree is a real job, loose stones a small one, tall grass is almost free (it is cut for hay).</summary>
    public double ClearingWork => Trees + Rubble * 0.3 + Plants * 0.05;

    /// <summary>Dry, known, free of other people's blocks and ruins, and not too uneven.</summary>
    public bool Usable(int maxRange) => AllKnown && Wet == 0 && Built == 0 && Ruins == 0 && Range <= maxRange;
}

/// <summary>
/// The land round a place, one column at a time: height, ground, water and cover (decision 370). Pure data, so the layout
/// planner can be tested on made-up land. Built from a source in one go; the game side fills it from the loaded chunks.
/// </summary>
public class LandMap
{
    public int MinX { get; }
    public int MinZ { get; }
    public int Size { get; }
    private readonly Column[] cols;

    public LandMap(int centerX, int centerZ, int radius)
    {
        Size = radius * 2 + 1;
        MinX = centerX - radius;
        MinZ = centerZ - radius;
        cols = new Column[Size * Size];
    }

    public int MaxX => MinX + Size - 1;
    public int MaxZ => MinZ + Size - 1;

    public void Build(ILandSource source)
    {
        for (int z = 0; z < Size; z++)
            for (int x = 0; x < Size; x++)
                cols[z * Size + x] = source.Sample(MinX + x, MinZ + z);
        FindFillable();
    }

    /// <summary>A pond up to this deep and this many columns, away from the map's edge and unloaded land, is filled rather than avoided.</summary>
    public const int MaxFillDepth = 2, MaxFillArea = 60;
    private bool[] fillable = Array.Empty<bool>();

    private void FindFillable()
    {
        fillable = new bool[cols.Length];
        var seen = new bool[cols.Length];
        var stack = new Stack<int>();
        var body = new List<int>();
        for (int start = 0; start < cols.Length; start++)
        {
            if (seen[start] || !cols[start].Known || !cols[start].Wet) continue;
            body.Clear();
            bool open = false;
            int deepest = 0;
            seen[start] = true; stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                body.Add(i);
                deepest = Math.Max(deepest, cols[i].WaterDepth);
                int x = i % Size, z = i / Size;
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = x + dx, nz = z + dz;
                    if (nx < 0 || nz < 0 || nx >= Size || nz >= Size) { open = true; continue; }   // runs off the map: could be a lake
                    int n = nz * Size + nx;
                    if (!cols[n].Known) { open = true; continue; }
                    if (!cols[n].Wet || seen[n]) continue;
                    seen[n] = true; stack.Push(n);
                }
            }
            if (open || deepest > MaxFillDepth || body.Count > MaxFillArea) continue;
            foreach (int i in body) fillable[i] = true;
        }
    }

    /// <summary>True for water that would be filled: a small shallow pond (decision 382).</summary>
    public bool Fillable(int x, int z) => Contains(x, z) && fillable.Length > 0 && fillable[(z - MinZ) * Size + (x - MinX)];

    /// <summary>The height people would stand on: the pond's surface where a pond would be filled, else the ground.</summary>
    public int SurfaceHeight(int x, int z)
    {
        var c = At(x, z);
        return Fillable(x, z) ? c.Height + c.WaterDepth : c.Height;
    }

    public bool Contains(int x, int z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;

    public Column At(int x, int z) => Contains(x, z) ? cols[(z - MinZ) * Size + (x - MinX)] : default;

    /// <summary>The biggest step in height to the four neighbours that are known (0 where nothing is known).</summary>
    public int Slope(int x, int z)
    {
        var c = At(x, z);
        if (!c.Known) return 0;
        int worst = 0;
        foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            var n = At(x + dx, z + dz);
            if (n.Known) worst = Math.Max(worst, Math.Abs(n.Height - c.Height));
        }
        return worst;
    }

    /// <summary>How a rectangle of land measures up. The level is the middle height, so digging and filling are least.</summary>
    public SiteFit Fit(int x, int z, int width, int depth)
    {
        var fit = new SiteFit { X = x, Z = z, Width = width, Depth = depth, AllKnown = true, MinHeight = int.MaxValue, MaxHeight = int.MinValue };
        var heights = new List<int>(width * depth);
        for (int dz = 0; dz < depth; dz++)
            for (int dx = 0; dx < width; dx++)
            {
                var c = At(x + dx, z + dz);
                if (!c.Known) { fit.AllKnown = false; continue; }
                bool fill = c.Wet && Fillable(x + dx, z + dz);
                int h = fill ? c.Height + c.WaterDepth : c.Height;
                heights.Add(h);
                fit.MinHeight = Math.Min(fit.MinHeight, h);
                fit.MaxHeight = Math.Max(fit.MaxHeight, h);
                if (fill) { fit.Filled++; fit.FillBlocks += c.WaterDepth; }
                else if (c.Wet) { fit.Wet++; if (c.WaterDepth > 2) fit.Deep++; }
                if ((c.Cover & Cover.Tree) != 0) fit.Trees++;
                if ((c.Cover & Cover.Plant) != 0) fit.Plants++;
                if ((c.Cover & Cover.Rubble) != 0) fit.Rubble++;
                if ((c.Cover & Cover.Built) != 0) fit.Built++;
                if ((c.Cover & Cover.Ruin) != 0) fit.Ruins++;
            }
        if (heights.Count == 0) { fit.MinHeight = fit.MaxHeight = 0; return fit; }
        heights.Sort();
        fit.Level = heights[heights.Count / 2];
        foreach (var h in heights) fit.LevelCost += Math.Abs(h - fit.Level);
        fit.LevelCost += fit.FillBlocks;
        return fit;
    }

    /// <summary>
    /// A rectangle holding a mound that can be taken off whole (decision 545): the ground two blocks round it lies about level,
    /// what stands higher inside is no more than the builders can cut and is all soil. The level is the ground round it.
    /// </summary>
    public SiteFit? Mound(int x, int z, int width, int depth)
    {
        const int Round = 2, Tallest = VintageTowns.Core.Building.Grounds.Foundation;
        var ring = new List<int>();
        for (int dz = -Round; dz < depth + Round; dz++)
            for (int dx = -Round; dx < width + Round; dx++)
            {
                if (dx >= 0 && dx < width && dz >= 0 && dz < depth) continue;
                var c = At(x + dx, z + dz);
                if (!c.Known) return null;
                ring.Add(c.Height);
            }
        ring.Sort();
        int level = ring[ring.Count / 2];
        if (ring[^1] > level + 1 || ring[0] < level - 3) return null;   // the rise runs out past the plot, or it falls away
        var fit = Fit(x, z, width, depth);
        if (!fit.AllKnown || fit.Wet > 0 || fit.Filled > 0 || fit.Built > 0 || fit.Ruins > 0) return null;
        if (fit.MinHeight < level - 2 || fit.MaxHeight <= level || fit.MaxHeight - level > Tallest) return null;
        fit.Level = level;
        fit.LevelCost = 0;
        for (int dz = 0; dz < depth; dz++)
            for (int dx = 0; dx < width; dx++)
            {
                var c = At(x + dx, z + dz);
                if (c.Height > level && c.SoilDepth < c.Height - level + 1) return null;   // rock in it: a shovel can't level this
                fit.LevelCost += Math.Abs(c.Height - level);
            }
        return fit;
    }

    /// <summary>
    /// A rectangle on a slope that can be made into a terrace (decision 549): it rises no more than six blocks, the part to be
    /// cut is all soil and the hollows take no more than sixty blocks of earth. The level leans low, so more is cut than filled.
    /// </summary>
    public SiteFit? Terrace(int x, int z, int width, int depth)
    {
        const int Rise = 6, MostFill = 60;
        var fit = Fit(x, z, width, depth);
        if (!fit.AllKnown || fit.Wet > 0 || fit.Filled > 0 || fit.Built > 0 || fit.Ruins > 0 || fit.Range > Rise) return null;
        var heights = new List<int>();
        for (int dz = 0; dz < depth; dz++)
            for (int dx = 0; dx < width; dx++) heights.Add(At(x + dx, z + dz).Height);
        heights.Sort();
        int level = heights[heights.Count * 35 / 100], fill = 0, cut = 0;
        for (int dz = 0; dz < depth; dz++)
            for (int dx = 0; dx < width; dx++)
            {
                var c = At(x + dx, z + dz);
                if (c.Height <= level) { fill += level - c.Height; continue; }
                if (c.SoilDepth < c.Height - level + 1) return null;
                cut += c.Height - level;
            }
        if (fill > MostFill) return null;
        fit.Level = level;
        fit.LevelCost = cut + fill;
        return fit;
    }

    /// <summary>
    /// The best rectangle of this size: usable, and the least levelling and clearing. Looks every <paramref name="stride"/> blocks.
    /// Null when nothing fits.
    /// </summary>
    public SiteFit? BestSite(int width, int depth, int maxRange, int stride = 2)
    {
        SiteFit? best = null;
        double bestScore = double.MaxValue;
        for (int z = MinZ; z + depth - 1 <= MaxZ; z += stride)
            for (int x = MinX; x + width - 1 <= MaxX; x += stride)
            {
                var fit = Fit(x, z, width, depth);
                if (!fit.Usable(maxRange)) continue;
                double score = fit.LevelCost + fit.ClearingWork;
                if (score < bestScore) { bestScore = score; best = fit; }
            }
        return best;
    }

    /// <summary>Counts for a plain-words summary.</summary>
    public LandStats Stats()
    {
        var s = new LandStats();
        int min = int.MaxValue, max = int.MinValue;
        for (int z = MinZ; z <= MaxZ; z++)
            for (int x = MinX; x <= MaxX; x++)
            {
                var c = At(x, z);
                s.Columns++;
                if (!c.Known) continue;
                s.Known++;
                min = Math.Min(min, c.Height); max = Math.Max(max, c.Height);
                int slope = Slope(x, z);
                if (slope <= 1) s.Flat++; else if (slope == 2) s.Gentle++; else s.Steep++;
                if (c.Wet) { s.Wet++; if (c.WaterDepth > 2) s.Deep++; }
                if ((c.Cover & Cover.Tree) != 0) s.Trees++;
                if ((c.Cover & Cover.Plant) != 0) s.Plants++;
                if ((c.Cover & Cover.Rubble) != 0) s.Rubble++;
                if ((c.Cover & Cover.Built) != 0) s.Built++;
                if ((c.Cover & Cover.Ruin) != 0) s.Ruins++;
                s.ByGround[c.Ground] = s.ByGround.GetValueOrDefault(c.Ground) + 1;
            }
        s.LowestHeight = s.Known == 0 ? 0 : min;
        s.HighestHeight = s.Known == 0 ? 0 : max;
        return s;
    }

    /// <summary>A picture of the land for a log: one letter per <paramref name="step"/> by <paramref name="step"/> blocks, north at the top.</summary>
    public string Picture(int step = 2)
    {
        var sb = new StringBuilder();
        for (int z = MinZ; z <= MaxZ; z += step)
        {
            for (int x = MinX; x <= MaxX; x += step) sb.Append(Letter(At(x, z), Slope(x, z)));
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public const string Key = "? unknown, ~ deep water, , shallow water, # built, R ruin, T tree, \" plants, ^ steep, : gentle slope, . flat soil, o stone, s sand, g gravel, c clay, * snow";

    /// <summary>The land map's letter for a column.</summary>
    public char LetterAt(int x, int z) => Letter(At(x, z), Slope(x, z));

    private static char Letter(Column c, int slope)
    {
        if (!c.Known) return '?';
        if (c.WaterDepth > 2) return '~';
        if (c.Wet) return ',';
        if ((c.Cover & Cover.Built) != 0) return '#';
        if ((c.Cover & Cover.Ruin) != 0) return 'R';
        if ((c.Cover & Cover.Tree) != 0) return 'T';
        if (slope >= 3) return '^';
        if ((c.Cover & Cover.Plant) != 0 && c.Ground == Ground.Soil) return '"';
        if (slope == 2) return ':';
        return c.Ground switch
        {
            Ground.Stone => 'o',
            Ground.Sand => 's',
            Ground.Gravel => 'g',
            Ground.Clay => 'c',
            Ground.Snow => '*',
            _ => '.',
        };
    }
}

public class LandStats
{
    public int Columns, Known, Flat, Gentle, Steep, Wet, Deep, Trees, Plants, Rubble, Built, Ruins, LowestHeight, HighestHeight;
    public Dictionary<Ground, int> ByGround { get; } = new();

    private double Pct(int n) => Known == 0 ? 0 : 100.0 * n / Known;

    public string Describe()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{Known} of {Columns} columns are loaded ({100.0 * Known / Math.Max(1, Columns):0}%). Height {LowestHeight} to {HighestHeight}.");
        sb.AppendLine($"Slope: flat {Pct(Flat):0}%, gentle {Pct(Gentle):0}%, steep {Pct(Steep):0}%.");
        sb.AppendLine($"Water: {Pct(Wet):0}% (deep {Pct(Deep):0}%).");
        sb.AppendLine($"Cover: trees {Pct(Trees):0}%, plants {Pct(Plants):0}%, loose stones {Pct(Rubble):0}%; built {Pct(Built):0}%, ruins {Pct(Ruins):0}%.");
        sb.AppendLine("Ground: " + string.Join(", ", ByGround.OrderByDescending(p => p.Value).Select(p => $"{p.Key.ToString().ToLowerInvariant()} {Pct(p.Value):0}%")) + ".");
        return sb.ToString();
    }
}
