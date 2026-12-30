using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Layout;

/// <summary>Plans a town's layout on a land map (docs/BUILD-0.1C.md step 3). Pure: no game types.</summary>
public static class LayoutPlanner
{
    public const int SquareSize = 25, RoadWidth = 7, MaxArm = 48, MinArm = 6, MaxRange = 3, Verge = 1, Gap = 2, MaxLots = 20;
    /// <summary>Streets forking off the main road (decision 523): how short is not worth it, how long at most, and the lots they add.</summary>
    public const int MinStreet = 18, MaxStreet = 40, MaxStreetLots = 32;
    public const int CivicWidth = 20, CivicDepth = 24, CivicReach = 40;
    /// <summary>A town with fewer lots than this takes terraced ones on a slope too (decision 549).</summary>
    public const int FewLots = 8;
    /// <summary>The widest water a road is bridged across, and the dry road it needs beyond (decision 550).</summary>
    public const int MaxSpan = 16, MinBank = 4;
    private static readonly (int W, int D)[] LotDims = { (12, 14), (8, 10), (16, 20), (8, 10), (12, 14), (8, 10) };
    private static readonly LotSize[] LotSizes = { LotSize.Medium, LotSize.Small, LotSize.Large, LotSize.Small, LotSize.Medium, LotSize.Small };

    public static TownLayout Plan(LandMap map, int centerX, int centerZ)
    {
        var layout = new TownLayout();

        if (!PlaceSquare(map, centerX, centerZ, layout)) return layout;
        layout.Valid = true;

        var arms = PlaceRoad(map, layout);
        PlaceCivic(map, layout);
        PlaceLots(map, layout, arms, 0, MaxLots);
        AddStreets(map, layout, Array.Empty<Rect>());
        if (layout.Lots.Count < FewLots) PlaceLots(map, layout, AllArms(layout), 0, FewLots, null, terraced: true);
        NoteFilling(map, layout);
        return layout;
    }

    /// <summary>Says how much pond filling the whole plan takes.</summary>
    private static void NoteFilling(LandMap map, TownLayout layout)
    {
        var rects = new List<Rect> { layout.Square };
        rects.AddRange(layout.RoadArms);
        if (layout.Civic is { } c) rects.Add(c);
        rects.AddRange(layout.Lots.Select(l => l.Area));
        int blocks = 0, columns = 0;
        foreach (var r in rects) { var fit = map.Fit(r.X, r.Z, r.Width, r.Depth); blocks += fit.FillBlocks; columns += fit.Filled; }
        if (columns > 0) layout.Notes.Add($"Small shallow ponds are filled: {columns} columns, {blocks} blocks of soil.");
    }

    // ---- the square ----

    private static bool PlaceSquare(LandMap map, int cx, int cz, TownLayout layout)
    {
        SiteFit? best = null;
        double bestScore = double.MaxValue;
        int reach = Math.Min(50, map.Size / 2 - SquareSize / 2 - 1);
        void Try(int x, int z)
        {
            var fit = map.Fit(x, z, SquareSize, SquareSize);
            if (!fit.AllKnown || fit.Built > 0 || fit.Ruins > 0) return;
            double dist = Math.Sqrt(Math.Pow(x + SquareSize / 2 - cx, 2) + Math.Pow(z + SquareSize / 2 - cz, 2));
            double score = fit.LevelCost + fit.ClearingWork + fit.Wet * 4 + fit.Deep * 8 + dist * 0.5;
            if (score < bestScore) { bestScore = score; best = fit; }
        }
        for (int z = cz - SquareSize / 2 - reach; z <= cz - SquareSize / 2 + reach; z += 2)
            for (int x = cx - SquareSize / 2 - reach; x <= cx - SquareSize / 2 + reach; x += 2)
                Try(x, z);
        if (best is { } b)   // look at the neighbours of the winner
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) if (dx != 0 || dz != 0) Try(b.X + dx, b.Z + dz);

        if (best is not { } s)
        {
            layout.Notes.Add("No ground near here is known and free of other people's blocks: nothing to plan on.");
            return false;
        }
        layout.Square = new Rect(s.X, s.Z, SquareSize, SquareSize);
        layout.SquareLevel = s.Level;
        layout.SquareClean = s.Usable(MaxRange);
        if (!layout.SquareClean)
            layout.Notes.Add($"The square is a poor site: height {s.MinHeight} to {s.MaxHeight}, levelling {s.LevelCost} blocks, {s.Wet} wet columns ({s.Deep} deep).");
        else if (s.LevelCost > 60)
            layout.Notes.Add($"The square needs {s.LevelCost} blocks of levelling.");
        return true;
    }

    // ---- the main road ----

    private static List<Arm> PlaceRoad(LandMap map, TownLayout layout)
    {
        var sq = layout.Square;
        var armsX = ArmsFor(map, sq, true, layout.SquareLevel);
        var armsZ = ArmsFor(map, sq, false, layout.SquareLevel);
        int lenX = armsX.Sum(a => a.Length), lenZ = armsZ.Sum(a => a.Length);
        // Straight east to west unless the land stops it, or the other way takes less earth (decision 296)
        bool alongX = lenX > lenZ || lenX == lenZ && armsX.Sum(a => a.Work) <= armsZ.Sum(a => a.Work);
        layout.RoadAlongX = alongX;
        foreach (var arm in alongX ? armsX : armsZ) { layout.RoadArms.Add(arm.Rect); layout.ArmLow.Add(arm.Low); layout.ArmHigh.Add(arm.High); }
        var chosen = alongX ? armsX : armsZ;
        if (layout.RoadArms.Count == 0)
            layout.Notes.Add("No road can leave the square: water, slopes or other people's blocks stop it every way.");
        else if (layout.RoadArms.Count == 1)
            layout.Notes.Add("The main road leaves the square one way only; the land stops it the other.");
        return chosen;
    }

    private record Arm(Rect Rect, bool AlongX, int Sign, int Length, int Across, int Start, int Low, int High, int Work);

    /// <summary>The two arms (before and after the square) along an axis, each as far as a straight 7-wide road goes.</summary>
    private static List<Arm> ArmsFor(LandMap map, Rect sq, bool alongX, int level)
    {
        int across = alongX ? sq.MidZ : sq.MidX;
        var arms = new List<Arm>();
        foreach (int sign in new[] { 1, -1 })
        {
            int edge = alongX ? (sign > 0 ? sq.MaxX : sq.X) : (sign > 0 ? sq.MaxZ : sq.Z);
            if (Walk(map, alongX, across, edge, sign, MaxArm, MinArm, null, level) is { } arm) arms.Add(arm);
        }
        return arms;
    }

    // ---- streets off the main road ----

    /// <summary>
    /// Streets the other ways (decision 523): from the square's other two sides, and one forking off each way from each arm of
    /// the main road, as far out as there is room, with lots along them. Nothing already planned or built is moved. Returns how
    /// many streets were added.
    /// </summary>
    public static int AddStreets(LandMap map, TownLayout layout, IReadOnlyList<Rect> keepOff)
    {
        if (!layout.Valid || layout.RoadArms.Count == 0) return 0;
        var sq = layout.Square;
        bool alongX = layout.RoadAlongX;
        var mains = layout.RoadArms.ToList();
        var blocked = keepOff.ToList();
        blocked.AddRange(layout.Lots.Select(l => l.Area));
        if (layout.Civic is { } civic) blocked.Add(civic);
        var streets = new List<Arm>();

        bool Add(Arm? street)
        {
            if (street == null) return false;
            streets.Add(street);
            layout.RoadArms.Add(street.Rect); layout.ArmLow.Add(street.Low); layout.ArmHigh.Add(street.High);
            return true;
        }

        // The cross street, out of the square's other two sides
        foreach (int sign in new[] { 1, -1 })
        {
            bool x = !alongX;
            int across = x ? sq.MidZ : sq.MidX, edge = x ? (sign > 0 ? sq.MaxX : sq.X) : (sign > 0 ? sq.MaxZ : sq.Z);
            Add(Walk(map, x, across, edge, sign, MaxArm, MinStreet, blocked, layout.SquareLevel));
        }
        // And the forks: from just past the paving, the furthest out that has room
        foreach (var main in mains)
        {
            int mid = alongX ? sq.MidX : sq.MidZ, road = alongX ? sq.MidZ : sq.MidX;
            int lo = alongX ? main.X : main.Z, hi = alongX ? main.MaxX : main.MaxZ;
            bool outward = Math.Abs(hi - mid) > Math.Abs(lo - mid);
            int near = outward ? lo : hi, far = outward ? hi : lo, step = outward ? 1 : -1;
            foreach (int side in new[] { -1, 1 })
                for (int at = far - step * (RoadWidth / 2); Math.Abs(at - near) >= RoadWidth; at -= step * 2)
                    {
                    // The street leaves at the height the main road has there, so the two meet
                    int level = layout.SquareLevel;
                    for (int a = near; a != at + step; a += step) level = Grade(map, alongX, road, a, level);
                    if (Add(Walk(map, !alongX, at, road + side, side, MaxStreet, MinStreet, blocked, level))) break;
                }
        }
        PlaceLots(map, layout, streets, mains.Count, MaxStreetLots, keepOff);
        return streets.Count;
    }

    /// <summary>The road's height at one row: that of the paved strip's ground, but no more than a block from the row before.</summary>
    private static int Grade(LandMap map, bool alongX, int across, int along, int before)
    {
        int sum = 0, n = 0;
        for (int a = across - RoadPlan.PavedWidth / 2; a <= across + RoadPlan.PavedWidth / 2; a++, n++)
            sum += alongX ? map.SurfaceHeight(along, a) : map.SurfaceHeight(a, along);
        return Math.Clamp((int)Math.Round(sum / (double)n), before - 1, before + 1);
    }

    /// <summary>
    /// A straight 7-wide strip from an edge, as far as what is in the way allows; null when too short. Steep ground does not stop
    /// it: the paving is cut and filled to a slope of a block a step, up to what can be levelled (decision 531).
    /// </summary>
    private static Arm? Walk(LandMap map, bool alongX, int across, int edge, int sign, int max, int min, IReadOnlyList<Rect>? keepOff, int start)
    {
        int half = RoadWidth / 2;
        int len = 0, grade = start, work = 0, cLo = int.MaxValue, cHi = int.MinValue;
        // Whether the row this far out can carry a road at all, and whether there is water in it
        bool Open(int i, out bool wet)
        {
            wet = false;
            int along = edge + sign * i;
            for (int a = across - half; a <= across + half; a++)
            {
                int ax = alongX ? along : a, az = alongX ? a : along;
                if (ax < map.MinX || ax > map.MaxX || az < map.MinZ || az > map.MaxZ) return false;
                var col = map.At(ax, az);
                if (!col.Known || (col.Cover & (Cover.Built | Cover.Ruin)) != 0 || keepOff?.Any(k => k.Contains(ax, az)) == true) return false;
                wet |= col.Wet && !map.Fillable(ax, az);
            }
            return true;
        }
        // Narrow water with a bank beyond that the road can meet is bridged (decision 550)
        int? Across(int i)
        {
            int far = i;
            while (far <= max && far - i <= MaxSpan && Open(far, out bool w) && w)
            {
                int along = edge + sign * far;
                for (int a = across - RoadPlan.PavedWidth / 2; a <= across + RoadPlan.PavedWidth / 2; a++)
                {
                    var col = map.At(alongX ? along : a, alongX ? a : along);
                    if (col.Wet && (col.Height + col.WaterDepth > grade + 1 || grade - (col.Height + col.WaterDepth) > 3)) return null;
                }
                far++;
            }
            if (far - i > MaxSpan || far + MinBank - 1 > max) return null;
            for (int j = far; j < far + MinBank; j++)
                if (!Open(j, out bool w) || w) return null;
            int bank = edge + sign * far;
            return Math.Abs((alongX ? map.SurfaceHeight(bank, across) : map.SurfaceHeight(across, bank)) - grade) <= 3 ? far : null;
        }
        for (int i = 1; i <= max; i++)
        {
            int along = edge + sign * i;
            if (!Open(i, out bool water)) break;
            if (water)
            {
                if (Across(i) is not { } beyond) break;
                work += (beyond - i) * 3;   // dry ground is preferred
                i = beyond - 1;
                continue;
            }
            int next = Grade(map, alongX, across, along, grade), move = 0;
            bool cliff = false;
            for (int a = across - RoadPlan.PavedWidth / 2; a <= across + RoadPlan.PavedWidth / 2; a++)
            {
                int off = Math.Abs((alongX ? map.SurfaceHeight(along, a) : map.SurfaceHeight(a, along)) - next);
                cliff |= off > RoadPlan.MaxLevelling;
                move += off;
            }
            if (cliff) break;
            grade = next;
            work += move;
            cLo = Math.Min(cLo, grade); cHi = Math.Max(cHi, grade);
            len = i;
        }
        if (len < min) return null;
        int near = edge + sign, far = edge + sign * len;
        int lowAlong = Math.Min(near, far);
        var rect = alongX ? new Rect(lowAlong, across - half, len, RoadWidth) : new Rect(across - half, lowAlong, RoadWidth, len);
        return new Arm(rect, alongX, sign, len, across, edge, cLo, cHi, work);
    }

    // ---- the civic site ----

    private static void PlaceCivic(LandMap map, TownLayout layout)
    {
        var sq = layout.Square;
        SiteFit? best = null;
        double bestScore = double.MaxValue;
        int cx = sq.MidX, cz = sq.MidZ;
        int range = MaxRange;
        for (int attempt = 0; attempt < 2 && best == null; attempt++, range = 6)
        for (int z = cz - CivicReach; z <= cz + CivicReach; z += 2)
            for (int x = cx - CivicReach; x <= cx + CivicReach; x += 2)
            {
                var area = new Rect(x, z, CivicWidth, CivicDepth);
                if (area.Overlaps(sq, 3) || layout.RoadArms.Any(a => area.Overlaps(a, 2))) continue;
                // Beside the square: a short walk, not out in the fields
                double dist = Math.Sqrt(Math.Pow(area.MidX - cx, 2) + Math.Pow(area.MidZ - cz, 2));
                if (dist > CivicReach) continue;
                var fit = map.Fit(x, z, CivicWidth, CivicDepth);
                if (!fit.Usable(range)) continue;
                double above = Math.Clamp(fit.Level - layout.SquareLevel, -6, 6);   // higher ground is better (decision 292)
                double score = fit.LevelCost + fit.ClearingWork + dist * 0.4 - above * 2.5;
                if (score < bestScore) { bestScore = score; best = fit; }
            }
        if (best is not { } c)
        {
            layout.Notes.Add("No site for the longhouse: nothing near the square is dry, level and free.");
            return;
        }
        layout.Civic = new Rect(c.X, c.Z, CivicWidth, CivicDepth);
        layout.CivicLevel = c.Level;
        layout.CivicLevelCost = c.LevelCost;
        int dx = layout.Civic.Value.MidX - cx, dz = layout.Civic.Value.MidZ - cz;
        // Its door faces the square
        layout.CivicFaces = Math.Abs(dx) > Math.Abs(dz) ? (dx > 0 ? Facing.West : Facing.East) : (dz > 0 ? Facing.North : Facing.South);
        if (range > MaxRange) layout.Notes.Add($"The civic site is on uneven ground (height range up to {range}): it needs {c.LevelCost} blocks of levelling.");
        if (c.Level < layout.SquareLevel)
            layout.Notes.Add("The civic site is lower than the square: no higher ground was level enough nearby.");
    }

    // ---- more room for a town that has run out (decision 548) ----

    private static Arm AsArm(TownLayout layout, int i)
    {
        var r = layout.RoadArms[i];
        bool alongX = r.Width == RoadWidth && r.Depth != RoadWidth ? false : r.Depth == RoadWidth && r.Width != RoadWidth || layout.RoadAlongX;
        return new Arm(r, alongX, 1, alongX ? r.Width : r.Depth, (alongX ? r.Z : r.X) + RoadWidth / 2, (alongX ? r.X : r.Z) - 1, 0, 0, 0);
    }

    private static List<Arm> AllArms(TownLayout layout) => Enumerable.Range(0, layout.RoadArms.Count).Select(i => AsArm(layout, i)).ToList();

    /// <summary>
    /// Finds a planned town more lots: along the roads it has, flat ones before terraced, and failing that along a new street
    /// off one of them. Nothing already planned or built is moved. Returns how many lots were added.
    /// </summary>
    public static int GrowLots(LandMap map, TownLayout layout, IReadOnlyList<Rect> keepOff, int want = 4)
    {
        if (!layout.Valid || layout.RoadArms.Count == 0) return 0;
        int before = layout.Lots.Count, most = before + want;
        foreach (bool terraced in new[] { false, true })
        {
            PlaceLots(map, layout, AllArms(layout), 0, most, keepOff, terraced);
            if (layout.Lots.Count > before) return layout.Lots.Count - before;
        }
        foreach (var parent in AllArms(layout))
            foreach (int side in new[] { -1, 1 })
            {
                var blocked = keepOff.Concat(layout.Lots.Select(l => l.Area)).Concat(layout.RoadArms.Where(a => a != parent.Rect)).Append(layout.Square).ToList();
                if (layout.Civic is { } civic) blocked.Add(civic);
                if (Fork(map, layout, parent, side, blocked) is not { } street) continue;
                layout.RoadArms.Add(street.Rect); layout.ArmLow.Add(street.Low); layout.ArmHigh.Add(street.High);
                foreach (bool terraced in new[] { false, true })
                {
                    PlaceLots(map, layout, new List<Arm> { street }, layout.RoadArms.Count - 1, most, keepOff, terraced);
                    if (layout.Lots.Count > before) return layout.Lots.Count - before;
                }
                int last = layout.RoadArms.Count - 1;   // a street with nothing along it is not worth laying
                layout.RoadArms.RemoveAt(last); layout.ArmLow.RemoveAt(last); layout.ArmHigh.RemoveAt(last);
            }
        return 0;
    }

    /// <summary>A street off one side of a road, as far out along it as there is room.</summary>
    private static Arm? Fork(LandMap map, TownLayout layout, Arm parent, int side, IReadOnlyList<Rect> blocked)
    {
        bool alongX = parent.AlongX;
        var main = parent.Rect;
        int mid = alongX ? layout.Square.MidX : layout.Square.MidZ, road = parent.Across;
        int lo = alongX ? main.X : main.Z, hi = alongX ? main.MaxX : main.MaxZ;
        bool outward = Math.Abs(hi - mid) > Math.Abs(lo - mid);
        int near = outward ? lo : hi, far = outward ? hi : lo, step = outward ? 1 : -1;
        for (int at = far - step * (RoadWidth / 2); Math.Abs(at - near) >= RoadWidth; at -= step * 2)
        {
            // The street leaves at the height the road has there, so the two meet
            int level = alongX ? map.SurfaceHeight(near, road) : map.SurfaceHeight(road, near);
            for (int a = near; a != at + step; a += step) level = Grade(map, alongX, road, a, level);
            if (Walk(map, !alongX, at, road + side, side, MaxStreet, MinStreet, blocked, level) is { } street) return street;
        }
        return null;
    }

    // ---- lots ----

    private static void PlaceLots(LandMap map, TownLayout layout, List<Arm> arms, int armNo, int most, IReadOnlyList<Rect>? keepOff = null, bool terraced = false)
    {
        var sq = layout.Square;
        foreach (var arm in arms)
        {
            foreach (int side in new[] { -1, 1 })
            {
                int cursor = 1, pick = 0;
                while (layout.Lots.Count < most)
                {
                    var (w, d) = LotDims[pick % LotDims.Length];
                    if (cursor + w - 1 > arm.Length) break;
                    var area = LotRect(arm, side, cursor, w, d);
                    var fit = map.Fit(area.X, area.Z, area.Width, area.Depth);
                    // Ground too uneven as it lies will still do if it is a mound of earth that fits inside the plot (decision 545)
                    bool mound = false;
                    if (!fit.Usable(MaxRange) && map.Mound(area.X, area.Z, area.Width, area.Depth) is { } cut) { fit = cut; mound = true; }
                    // And, when flat ones are short, a slope of earth that can be terraced (decision 549)
                    if (!mound && terraced && !fit.Usable(MaxRange) && map.Terrace(area.X, area.Z, area.Width, area.Depth) is { } step) { fit = step; mound = true; }
                    bool free = (mound || fit.Usable(MaxRange)) && !area.Overlaps(sq) && !(layout.Civic is { } c && area.Overlaps(c, 1))
                                && !layout.Lots.Any(l => l.Area.Overlaps(area, 1))
                                && !layout.RoadArms.Any(a => a.Overlaps(area))
                                && keepOff?.Any(k => k.Overlaps(area, 1)) != true;
                    if (free)
                    {
                        layout.Lots.Add(new Lot
                        {
                            Area = area, Size = LotSizes[pick % LotSizes.Length], Arm = armNo,
                            Faces = arm.AlongX ? (side < 0 ? Facing.South : Facing.North) : (side < 0 ? Facing.East : Facing.West),
                            Level = fit.Level, LevelCost = fit.LevelCost, Trees = fit.Trees, Plants = fit.Plants, Rubble = fit.Rubble, Cut = mound,
                        });
                        cursor += w + Gap;
                        pick++;
                    }
                    else cursor += 4;
                }
            }
            armNo++;
        }
        if (layout.Lots.Count == 0 && arms.Count > 0) layout.Notes.Add("No lot fits along the road: the ground beside it is wet, uneven or taken.");
    }

    private static Rect LotRect(Arm arm, int side, int cursor, int frontage, int depth)
    {
        int half = RoadWidth / 2;
        // along the road: frontage cells starting at the cursor, counted outward from the square
        int alongMin = arm.Sign > 0 ? arm.Start + cursor : arm.Start - cursor - (frontage - 1);
        int acrossMin = side < 0 ? arm.Across - half - Verge - depth : arm.Across + half + Verge + 1;
        return arm.AlongX ? new Rect(alongMin, acrossMin, frontage, depth) : new Rect(acrossMin, alongMin, depth, frontage);
    }
}
