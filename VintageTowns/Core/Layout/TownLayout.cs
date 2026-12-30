using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Layout;

/// <summary>A rectangle of land: X and Z are the lowest corner, width runs along X and depth along Z.</summary>
public readonly record struct Rect(int X, int Z, int Width, int Depth)
{
    public int MaxX => X + Width - 1;
    public int MaxZ => Z + Depth - 1;
    public int MidX => X + Width / 2;
    public int MidZ => Z + Depth / 2;
    public bool Contains(int x, int z) => x >= X && x <= MaxX && z >= Z && z <= MaxZ;
    public bool Overlaps(Rect o, int margin = 0) => X - margin <= o.MaxX && o.X <= MaxX + margin && Z - margin <= o.MaxZ && o.Z <= MaxZ + margin;
    public override string ToString() => $"{X - BlockCoord.MapOffsetX}, {Z - BlockCoord.MapOffsetZ} to {MaxX - BlockCoord.MapOffsetX}, {MaxZ - BlockCoord.MapOffsetZ}";
}

/// <summary>The way a building's door faces: north is towards lower Z, east towards higher X.</summary>
public enum Facing { North, East, South, West }

public enum LotSize { Small, Medium, Large }

public class Lot
{
    public Rect Area;
    public LotSize Size;
    public Facing Faces;
    public int Level, LevelCost, Trees, Plants, Rubble;
    /// <summary>A mound stands on it that is taken off down to <see cref="Level"/> before building.</summary>
    public bool Cut;
    /// <summary>Which arm of the main road it stands on, counting the first arm as 0.</summary>
    public int Arm;
}

/// <summary>
/// A town's planned layout (decisions 287 to 297 and 310): a 25 by 25 square, one straight main road running out of two
/// sides of it, a civic site on higher ground beside the square for the longhouse, and lots along the road.
/// </summary>
public class TownLayout
{
    public bool Valid;
    public Rect Square;
    public int SquareLevel;
    /// <summary>False when the square needs a lot of levelling, is partly wet or otherwise a poor site (see Notes).</summary>
    public bool SquareClean;
    public bool RoadAlongX;
    public List<Rect> RoadArms { get; } = new();

    /// <summary>One rectangle round everything planned, with a margin: inside it is town, and only what is in the way is felled (decision 533).</summary>
    public Rect Extent(int margin)
    {
        var all = new List<Rect>(RoadArms) { Square };
        all.AddRange(Lots.Select(l => l.Area));
        if (Civic is { } c) all.Add(c);
        int x = all.Min(r => r.X) - margin, z = all.Min(r => r.Z) - margin;
        return new Rect(x, z, all.Max(r => r.MaxX) + margin - x + 1, all.Max(r => r.MaxZ) + margin - z + 1);
    }
    /// <summary>The lowest and highest ground along each arm's centre line, for drawing.</summary>
    public List<int> ArmLow { get; } = new();
    public List<int> ArmHigh { get; } = new();
    public Rect? Civic;
    public Facing CivicFaces;
    public int CivicLevel, CivicLevelCost;
    public List<Lot> Lots { get; } = new();
    public List<string> Notes { get; } = new();
    /// <summary>The streets off the main road are planned (decision 523).</summary>
    public bool Streets = true;

    static RectData ToData(Rect r) => new() { X = r.X, Z = r.Z, Width = r.Width, Depth = r.Depth };
    static Rect FromData(RectData r) => new(r.X, r.Z, r.Width, r.Depth);

    public LayoutData ToData(double totalDays)
    {
        var d = new LayoutData
        {
            Valid = Valid, Square = ToData(Square), SquareLevel = SquareLevel, SquareClean = SquareClean, RoadAlongX = RoadAlongX,
            HasCivic = Civic != null, Civic = Civic is { } c ? ToData(c) : new(), CivicFaces = (int)CivicFaces,
            CivicLevel = CivicLevel, CivicLevelCost = CivicLevelCost, PlannedTotalDays = totalDays, Streets = Streets,
        };
        foreach (var a in RoadArms) d.Arms.Add(ToData(a));
        d.ArmLow.AddRange(ArmLow); d.ArmHigh.AddRange(ArmHigh);
        foreach (var l in Lots)
            d.Lots.Add(new LotData { Area = ToData(l.Area), Size = (int)l.Size, Faces = (int)l.Faces, Level = l.Level, LevelCost = l.LevelCost, Arm = l.Arm, Trees = l.Trees, Plants = l.Plants, Rubble = l.Rubble, Cut = l.Cut });
        d.Notes.AddRange(Notes);
        return d;
    }

    public static TownLayout FromData(LayoutData d)
    {
        var t = new TownLayout
        {
            Valid = d.Valid, Streets = d.Streets, Square = FromData(d.Square), SquareLevel = d.SquareLevel, SquareClean = d.SquareClean, RoadAlongX = d.RoadAlongX,
            Civic = d.HasCivic ? FromData(d.Civic) : null, CivicFaces = (Facing)d.CivicFaces, CivicLevel = d.CivicLevel, CivicLevelCost = d.CivicLevelCost,
        };
        foreach (var a in d.Arms) t.RoadArms.Add(FromData(a));
        t.ArmLow.AddRange(d.ArmLow); t.ArmHigh.AddRange(d.ArmHigh);
        foreach (var l in d.Lots)
            t.Lots.Add(new Lot { Area = FromData(l.Area), Size = (LotSize)l.Size, Faces = (Facing)l.Faces, Level = l.Level, LevelCost = l.LevelCost, Arm = l.Arm, Trees = l.Trees, Plants = l.Plants, Rubble = l.Rubble, Cut = l.Cut });
        t.Notes.AddRange(d.Notes);
        return t;
    }

    public string Describe()
    {
        var sb = new StringBuilder();
        if (!Valid) { foreach (var n in Notes) sb.AppendLine(n); return sb.ToString(); }
        sb.AppendLine($"Square (25 by 25): {Square}, level {SquareLevel}{(SquareClean ? "" : " (poor site)")}.");
        sb.AppendLine($"Main road runs {(RoadAlongX ? "east to west" : "north to south")}, {RoadArms.Count} arm(s): " + string.Join("; ", RoadArms.Select(a => $"{a} ({(RoadAlongX ? a.Width : a.Depth)} long)")) + ".");
        sb.AppendLine(Civic is { } c ? $"Civic site for the longhouse: {c}, level {CivicLevel}, facing {CivicFaces.ToString().ToLowerInvariant()}, levelling {CivicLevelCost} blocks." : "No civic site found.");
        foreach (var size in new[] { LotSize.Small, LotSize.Medium, LotSize.Large })
            sb.AppendLine($"{size} lots: {Lots.Count(l => l.Size == size)}.");
        sb.AppendLine($"Lots in all: {Lots.Count}, levelling {Lots.Sum(l => l.LevelCost)} blocks, clearing {Lots.Sum(l => l.Trees)} trees.");
        foreach (var n in Notes) sb.AppendLine("Note: " + n);
        return sb.ToString();
    }

    /// <summary>The map's picture with the plan drawn over it: S square, = road, C civic site, s m L lots.</summary>
    public string Picture(LandMap map, int step = 2)
    {
        var sb = new StringBuilder();
        for (int z = map.MinZ; z <= map.MaxZ; z += step)
        {
            for (int x = map.MinX; x <= map.MaxX; x += step) sb.Append(Mark(map, x, z));
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public const string Key = "S square, = main road, C civic site, s m L small, medium, large lot; the rest as the land map";

    private char Mark(LandMap map, int x, int z)
    {
        if (Valid)
        {
            if (Square.Contains(x, z)) return 'S';
            foreach (var a in RoadArms) if (a.Contains(x, z)) return '=';
            if (Civic is { } c && c.Contains(x, z)) return 'C';
            foreach (var l in Lots) if (l.Area.Contains(x, z)) return l.Size == LotSize.Small ? 's' : l.Size == LotSize.Medium ? 'm' : 'L';
        }
        return map.LetterAt(x, z);
    }
}
