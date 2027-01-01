using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Core;

public enum SupplyKind { Berries, Reeds, Mushroom, Sticks, Branches, Stones, Flint, WildCrop, Grass, Tule }

/// <summary>Something known to lie somewhere: a flat spot on the map, what is there, and how much was seen (decision 539).</summary>
[ProtoContract]
public class SupplyNote
{
    [ProtoMember(1)] public int X { get; set; }
    [ProtoMember(2)] public int Z { get; set; }
    [ProtoMember(3)] public SupplyKind Kind { get; set; }
    [ProtoMember(4)] public int Count { get; set; }
    /// <summary>Somebody went and found nothing to be had: not tried again before this day.</summary>
    [ProtoMember(5)] public double SkipUntil { get; set; }
}

/// <summary>
/// What a town knows lies round it, kept as one note for each kind in each chunk column, so the land itself need not stay loaded.
/// Height is left out: it is the ground, found when somebody gets there.
/// </summary>
public static class SupplyLog
{
    public const int Column = 32;

    public static long Key(int cx, int cz) => ((long)cx << 32) | (uint)cz;

    /// <summary>Writes down what a column holds now, in place of what was known of it.</summary>
    public static void Record(TownData town, int cx, int cz, IEnumerable<(SupplyKind kind, int x, int z)> found, double day)
    {
        bool Here(SupplyNote n) => n.X / Column == cx && n.Z / Column == cz;
        var skipped = town.Supplies.Where(Here).ToDictionary(n => n.Kind, n => n.SkipUntil);
        town.Supplies.RemoveAll(Here);
        foreach (var kind in found.GroupBy(f => f.kind))
            town.Supplies.Add(new SupplyNote
            {
                X = kind.First().x, Z = kind.First().z, Kind = kind.Key, Count = kind.Count(), SkipUntil = skipped.GetValueOrDefault(kind.Key),
            });
        town.Surveyed[Key(cx, cz)] = day;
    }

    /// <summary>The furthest a town ever goes for supplies, and the most places of one kind worth remembering.</summary>
    public const int Furthest = 384, Remembered = 150;

    /// <summary>
    /// Forgets what a town would never go to: this list is most of what a town takes to save, and a world may hold hundreds of towns.
    /// </summary>
    public static void Trim(TownData town)
    {
        var c = town.Center;
        int Away(SupplyNote n) => Math.Max(Math.Abs(n.X - c.X), Math.Abs(n.Z - c.Z));
        var keep = town.Supplies.Where(n => Away(n) <= Furthest).GroupBy(n => n.Kind)
            .SelectMany(kind => kind.OrderBy(Away).Take(Remembered)).ToList();
        town.Supplies.Clear();
        town.Supplies.AddRange(keep);
    }

    /// <summary>The nearest note of a wanted kind within reach of the town, seen from where someone stands.</summary>
    public static SupplyNote? Nearest(TownData town, int reach, Func<SupplyKind, bool> wanted, double day, int fromX, int fromZ) =>
        town.Supplies.Where(n => wanted(n.Kind) && n.SkipUntil <= day
                && Math.Max(Math.Abs(n.X - town.Center.X), Math.Abs(n.Z - town.Center.Z)) <= reach)
            .OrderBy(n => (long)(n.X - fromX) * (n.X - fromX) + (long)(n.Z - fromZ) * (n.Z - fromZ))
            .FirstOrDefault();

    /// <summary>How far the planned town stretches from its middle.</summary>
    public static int Edge(TownData town)
    {
        if (town.Layout is not { Valid: true } data) return town.Radius;
        var r = TownLayout.FromData(data).Extent(0);
        var c = town.Center;
        int far = new[] { Math.Abs(r.X - c.X), Math.Abs(r.MaxX - c.X), Math.Abs(r.Z - c.Z), Math.Abs(r.MaxZ - c.Z) }.Max();
        return Math.Clamp(far, 24, 160);
    }
}
