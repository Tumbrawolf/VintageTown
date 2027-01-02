using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>Gives a planned town its own farm, digging and forestry areas, and more as it grows (decision 428).</summary>
public class AreaWork
{
    private const int Radius = 96;
    private const long RetryMs = 5 * 60_000;
    private readonly ICoreServerAPI api;
    private readonly Action<TownData> onChanged;
    private readonly Dictionary<string, (long at, int people)> looked = new();
    private readonly HashSet<string> unfielded = new();
    private readonly HashSet<string> unpitted = new();

    public AreaWork(ICoreServerAPI api, Action<TownData> onChanged)
    {
        this.api = api;
        this.onChanged = onChanged;
    }

    private static Rect RectOf(RectData r) => new(r.X, r.Z, r.Width, r.Depth);

    private readonly Dictionary<string, long> streetTried = new();

    /// <summary>A town planned with only its main road gets the other streets (decision 523), round what already stands.</summary>
    private void AddStreets(TownData town)
    {
        var data = town.Layout!;
        long now = api.World.ElapsedMilliseconds;
        if (data.Streets || streetTried.TryGetValue(town.Id, out var last) && now - last < RetryMs) return;
        streetTried[town.Id] = now;
        var layout = TownLayout.FromData(data);
        var keepOff = KeepOff(town);
        var map = new LandMap(town.Center.X, town.Center.Z, Radius);
        map.Build(new GameLandSource(api.World.BlockAccessor));
        int added = LayoutPlanner.AddStreets(map, layout, keepOff);
        if (added == 0) return;   // tried again later: land not loaded yet looks like no room
        layout.Streets = true;
        town.Layout = layout.ToData(data.PlannedTotalDays);
        TownRegistry.Record(town, api.World.Calendar.TotalDays, $"The town has planned {added} more street(s) off its main road.");
        api.Logger.Notification("[VintageTowns] {0}: planned {1} more street(s)", town.Name, added);
        onChanged(town);
    }

    private readonly Dictionary<string, long> lotsTried = new();

    /// <summary>A town with nowhere left to build plans more lots, on a new street if need be (decision 548).</summary>
    public void MoreLots(TownData town)
    {
        if (town.Layout is not { Valid: true } data) return;
        long now = api.World.ElapsedMilliseconds;
        if (lotsTried.TryGetValue(town.Id, out var last) && now - last < RetryMs) return;
        lotsTried[town.Id] = now;
        var layout = TownLayout.FromData(data);
        var keepOff = KeepOff(town);
        keepOff.Add(Districts.KilnYard(layout));
        var map = new LandMap(town.Center.X, town.Center.Z, Radius);
        map.Build(new GameLandSource(api.World.BlockAccessor));
        int added = LayoutPlanner.GrowLots(map, layout, keepOff);
        if (added == 0) return;
        town.Layout = layout.ToData(data.PlannedTotalDays);
        TownRegistry.Record(town, api.World.Calendar.TotalDays, $"The town was short of room and has planned {added} more plot(s).");
        api.Logger.Notification("[VintageTowns] {0}: planned {1} more lot(s)", town.Name, added);
        onChanged(town);
    }

    private readonly Dictionary<string, long> plotTried = new();
    /// <summary>How far round its work a plot is looked for.</summary>
    private const int PlotReach = 72;

    /// <summary>A plot for a work building beside its work (decision 615). After finding none it is not looked for again for a while.</summary>
    public WorkPlot? PlotFor(TownData town, Core.Building.Design design)
    {
        if (town.Layout is not { Valid: true } data) return null;
        string id = $"{town.Id}:{design.Key}";
        long now = api.World.ElapsedMilliseconds;
        if (plotTried.TryGetValue(id, out var last) && now - last < RetryMs) return null;
        var layout = TownLayout.FromData(data);
        (int x, int z) square = (layout.Square.MidX, layout.Square.MidZ);
        var anchor = AnchorOf(town, layout, design);

        var keepOff = KeepOff(town);
        keepOff.Add(layout.Square);
        keepOff.AddRange(layout.RoadArms);
        keepOff.AddRange(layout.Lots.Select(l => l.Area));
        if (layout.Civic is { } civic) keepOff.Add(civic);
        keepOff.Add(Districts.KilnYard(layout));
        foreach (var job in WorkAreas.AllJobs.Append(WorkAreas.Forestry).Distinct())
            keepOff.AddRange(WorkAreas.Pair(town.Markers, job).areas.Select(a => new Rect(a.MinX, a.MinZ, a.MaxX - a.MinX + 1, a.MaxZ - a.MinZ + 1)));
        foreach (var spot in new[] { town.CharPit, town.Forge, town.Mould, town.Mine?.Entry, town.Mine?.Ore })
            if (spot is { } b) keepOff.Add(new Rect(b.X - 3, b.Z - 3, 7, 7));

        var map = new LandMap(anchor.x, anchor.z, PlotReach);
        map.Build(new GameLandSource(api.World.BlockAccessor));
        var roads = new List<Rect>(layout.RoadArms) { layout.Square };
        var plot = WorkPlots.Find(map, design, anchor, square, keepOff, (x, z) => roads.Any(r => r.Contains(x, z)));
        if (plot == null) plotTried[id] = now;
        else plotTried.Remove(id);
        return plot;
    }

    /// <summary>
    /// Free ground near the square, outside the planned plots, offered nearest first until one is taken for the cellar (decision 618).
    /// It must be possible to walk from it to a road without crossing water.
    /// </summary>
    public void CellarPatch(TownData town, System.Func<Rect, System.Collections.Generic.List<Rect>, bool> take, int side = Core.Building.Cellar.Outline)
    {
        if (town.Layout is not { Valid: true } data) return;
        var layout = TownLayout.FromData(data);
        var keepOff = KeepOff(town);
        keepOff.Add(layout.Square);
        keepOff.AddRange(layout.RoadArms);
        keepOff.AddRange(layout.Lots.Select(l => l.Area));
        if (layout.Civic is { } civic) keepOff.Add(civic);
        keepOff.Add(Districts.KilnYard(layout));
        int size = side, midX = layout.Square.MidX, midZ = layout.Square.MidZ;
        var map = new LandMap(midX, midZ, PlotReach);
        map.Build(new GameLandSource(api.World.BlockAccessor));
        var roads = new System.Collections.Generic.List<Rect>(layout.RoadArms) { layout.Square };
        var patches = new System.Collections.Generic.List<Rect>();
        for (int z = map.MinZ + 1; z + size < map.MaxZ; z += 2)
            for (int x = map.MinX + 1; x + size < map.MaxX; x += 2)
                patches.Add(new Rect(x, z, size, size));
        foreach (var patch in patches.OrderBy(p => (p.MidX - midX) * (p.MidX - midX) + (p.MidZ - midZ) * (p.MidZ - midZ)))
        {
            if (keepOff.Any(k => k.Overlaps(patch, 1))) continue;
            var fit = map.Fit(patch.X, patch.Z, patch.Width, patch.Depth);
            if (!fit.AllKnown || fit.Built > 0 || fit.Ruins > 0 || fit.Wet > 0) continue;
            if (Core.Building.Grounds.Path((patch.MidX, patch.MidZ), (x, z) => roads.Any(r => r.Contains(x, z)), (x, z) => !map.Contains(x, z) || !map.At(x, z).Wet) == null) continue;
            if (take(patch, keepOff)) return;
        }
    }

    /// <summary>The spot a work building wants to stand beside.</summary>
    private static (int x, int z) AnchorOf(TownData town, TownLayout layout, Core.Building.Design design)
    {
        (int x, int z) Mid(Rect r) => (r.MidX, r.MidZ);
        (int x, int z)? Marked(string job)
        {
            var areas = WorkAreas.Pair(town.Markers, job).areas.ToList();
            return areas.Count == 0 ? null : (((areas[0].MinX + areas[0].MaxX) / 2), ((areas[0].MinZ + areas[0].MaxZ) / 2));
        }
        if (design == Core.Building.Design.Farmhouse)
            return Marked(WorkAreas.Farm) ?? (Districts.Fields(layout).Count > 0 ? Mid(Districts.Fields(layout)[0]) : Mid(layout.Square));
        if (design == Core.Building.Design.Lumberyard)
            return Marked(WorkAreas.Forestry) ?? (Districts.Woods(layout).Count > 0 ? Mid(Districts.Woods(layout)[0]) : Mid(layout.Square));
        if (design == Core.Building.Design.MinersHut && town.Quarries.Count > 0)
        {
            var q = town.Quarries.FirstOrDefault(q => !q.Done) ?? town.Quarries[0];
            return (q.MinX + q.Size / 2, q.MinZ + q.Size / 2);
        }
        if (design == Core.Building.Design.Smithy || design == Core.Building.Design.CraftHouse) return Mid(Districts.KilnYard(layout));
        return Mid(layout.Square);
    }

    /// <summary>Everything the town has built on or means to: nothing is dug there for its own sake.</summary>
    public List<Rect> Planned(TownData town)
    {
        var taken = KeepOff(town);
        if (town.Layout is { Valid: true } data)
        {
            var layout = TownLayout.FromData(data);
            taken.Add(layout.Square);
            taken.AddRange(layout.RoadArms);
            taken.AddRange(layout.Lots.Select(l => l.Area));
            if (layout.Civic is { } civic) taken.Add(civic);
            taken.Add(Districts.KilnYard(layout));
            foreach (var district in Districts.For(layout).Values) taken.AddRange(district);
        }
        foreach (var spot in new[] { town.CharPit, town.Forge, town.Mould, town.Mine?.Entry, town.Mine?.Ore })
            if (spot is { } b) taken.Add(new Rect(b.X - 4, b.Z - 4, 9, 9));
        if (town.Apiary is { } bees) taken.Add(new Rect(bees.X - 6, bees.Z - 7, 13, 15));
        return taken;
    }

    /// <summary>Ground already spoken for: buildings, old pits, work areas in use and the cellar.</summary>
    private List<Rect> KeepOff(TownData town)
    {
        var keepOff = town.Built.Append(town.Site).Where(b => b != null).Select(b => RectOf(b!.Area)).ToList();
        keepOff.AddRange(town.Built.Append(town.Site).Where(b => b?.Yard != null).Select(b => RectOf(b!.Yard!)));
        keepOff.AddRange(town.PitStores.Concat(town.PitFields).Concat(town.PitReeds).Select(p => new Rect(p.MinX - 2, p.MinZ - 2, p.MaxX - p.MinX + 5, p.MaxZ - p.MinZ + 5)));
        keepOff.AddRange(town.Quarries.Select(q => new Rect(q.MinX - 3, q.MinZ - 3, q.Size + 6, q.Size + 6)));
        keepOff.AddRange(town.Yards.Select(y => new Rect(y.MinX - 2, y.MinZ - 2, Spoil.Width + 4, Spoil.YardDeep + 4)));
        if (town.Pen is { } pen) keepOff.Add(new Rect(pen.MinX - 2, pen.MinZ - 2, pen.MaxX - pen.MinX + 5, pen.MaxZ - pen.MinZ + 5));
        foreach (var job in WorkAreas.AllJobs)
            keepOff.AddRange(WorkAreas.Pair(town.Markers, job).areas.Where(a => !(a.Planned && job is WorkAreas.Farm or WorkAreas.Digging && Untouched(a))).Select(a => new Rect(a.MinX - 2, a.MinZ - 2, a.Width + 4, a.Depth + 4)));
        if (town.Graveyard is { } yard) keepOff.Add(RectOf(yard));
        keepOff.AddRange(Membership.Lots(town));
        if (town.Cellar is { } c) keepOff.Add(new Rect(c.X - 2, c.Z - 2, Core.Building.Cellar.Outline + 2, Core.Building.Cellar.Outline + 2));
        foreach (var w in town.Wells()) keepOff.Add(new Rect(w.X - WellPlan.Keep, w.Z - WellPlan.Keep, 2 * WellPlan.Keep + 1, 2 * WellPlan.Keep + 1));
        return keepOff;
    }

    /// <summary>Ground nobody has worked yet: no tilled soil in a field, no digging in a pit. Unloaded ground counts as worked.</summary>
    private bool Untouched(WorkArea a)
    {
        var ba = api.World.BlockAccessor;
        int ground = a.CornerA.Y - 1;
        // A fence round it means the town has started on it
        for (int x = a.MinX - PitPlan.FenceOut; x <= a.MaxX + PitPlan.FenceOut; x++)
        {
            var side = new BlockPos(x, ground + 1, a.MinZ - PitPlan.FenceOut);
            if (ba.GetBlock(side).Code?.Path.Contains("fence") == true || ba.GetBlock(side.DownCopy()).Code?.Path.Contains("fence") == true) return false;
        }
        for (int x = a.MinX; x <= a.MaxX; x++)
            for (int z = a.MinZ; z <= a.MaxZ; z++)
            {
                if (ba.GetChunkAtBlockPos(new BlockPos(x, ground, z)) == null) return false;
                if (a.Job == WorkAreas.Digging)
                {
                    int top = ba.GetRainMapHeightAt(x, z);
                    // Dug ground is low, or bare soil where the turf was
                    if (top < ground - 2 || ba.GetBlock(new BlockPos(x, top, z)).Code?.Path.EndsWith("-none") == true) return false;
                }
                else
                    for (int y = ground - 2; y <= ground + 2; y++)
                        if (ba.GetBlock(new BlockPos(x, y, z)) is Vintagestory.GameContent.BlockFarmland) return false;
            }
        return true;
    }

    private readonly System.Collections.Generic.Dictionary<string, long> yardSought = new();

    /// <summary>A town that digs sets aside a yard for what comes out, and another once crates fill that one (decision 593).</summary>
    public void PlanSpoilYard(TownData town)
    {
        if (town.Layout is not { Valid: true } || town.Yards.Count >= Spoil.Most || town.Npcs.All(n => n.Job != Jobs.Miner && n.Job != Jobs.Digger)) return;
        if (town.Yards.Count > 0 && (SpoilWork.CrateSpot(api.World, town) != null || !SpoilWork.CrateDue(api.World, town))) return;
        long now = api.World.ElapsedMilliseconds;
        if (yardSought.TryGetValue(town.Id, out var at) && now - at < 300_000) return;
        yardSought[town.Id] = now;
        var taken = Planned(town);
        if (SpoilWork.FindSite(api.World.BlockAccessor, town, taken, out string why) is not { } yard)
        {
            api.Logger.Notification("[VintageTowns] {0} found no ground for a spoil yard: {1}", town.Name, why);
            return;
        }
        town.Yards.Add(yard);
        int y = yard.Y + 1;
        ShedWork.MarkStore(town, new BlockCoord(yard.MinX, y, yard.MinZ + Spoil.StonesFrom), new BlockCoord(yard.MinX + Spoil.Width - 1, y, yard.MinZ + Spoil.StonesFrom + Spoil.StonesDeep - 1), "stones");
        ShedWork.MarkStore(town, new BlockCoord(yard.MinX, y, yard.MinZ + Spoil.OreFrom), new BlockCoord(yard.MinX + Spoil.Width - 1, y, yard.MinZ + Spoil.OreFrom + Spoil.OreDeep - 1), "ore");
        TownRegistry.Record(town, api.World.Calendar.TotalDays, "The town set aside a yard for what it digs.");
        api.Logger.Notification("[VintageTowns] {0} set aside a spoil yard at {1}, {2}, {3}", town.Name, yard.MinX, yard.Y, yard.MinZ);
        onChanged(town);
    }

    private readonly System.Collections.Generic.Dictionary<string, long> quarrySought = new();

    /// <summary>A town with a miner marks out a quarry near home, once it has ground for one (decision 585).</summary>
    public void PlanQuarry(TownData town)
    {
        if (town.Layout is not { Valid: true } || QuarryWork.Active(town) != null || town.Npcs.All(n => n.Job != Jobs.Miner)) return;
        long now = api.World.ElapsedMilliseconds;
        if (quarrySought.TryGetValue(town.Id, out var at) && now - at < 300_000) return;
        quarrySought[town.Id] = now;
        var taken = Planned(town);
        int size = Quarrying.SizeFor(town.Mouths);
        var found = QuarryWork.Find(api.World.BlockAccessor, town, size, taken)
            ?? (size > Quarrying.Small ? QuarryWork.Find(api.World.BlockAccessor, town, Quarrying.Small, taken) : null);
        if (found == null) return;
        town.Quarries.Add(found);
        TownRegistry.Record(town, api.World.Calendar.TotalDays, $"The town marked out a quarry {found.Size} by {found.Size}.");
        api.Logger.Notification("[VintageTowns] {0} marked out a {1} x {1} quarry at {2}, {3}, {4}", town.Name, found.Size, found.MinX, found.Top, found.MinZ);
        onChanged(town);
    }

    private void RaisePlot(TownData town, LandMap map, List<Rect> taken)
    {
        if (town.SoilPlots.Count >= SoilPlots.Most || SoilPlots.Spot(map, town.Center.X, town.Center.Z, taken) is not { } bare) return;
        var spot = bare.area;
        town.SoilPlots.Add(new PitStoreData { MinX = spot.X, MinZ = spot.Z, MaxX = spot.MaxX, MaxZ = spot.MaxZ, FloorY = bare.level, RimY = bare.level + 1 });
        int id = town.Markers.Count == 0 ? 1 : town.Markers.Max(m => m.Area) + 1;
        town.Markers.Add(new WorkMarker { Job = WorkAreas.Farm, Pos = new BlockCoord(spot.X, bare.level + 2, spot.Z), Area = id });
        town.Markers.Add(new WorkMarker { Job = WorkAreas.Farm, Pos = new BlockCoord(spot.MaxX, bare.level + 2, spot.MaxZ), Area = id });
        TownRegistry.Record(town, api.World.Calendar.TotalDays, $"With no ground for a field, the town raised a plot on the rock at {spot}; soil is to be carried to it.");
        api.Logger.Notification("[VintageTowns] {0} planned a raised plot: {1}, {2} blocks of soil", town.Name, spot, bare.soil);
        onChanged(town);
    }

    /// <summary>A raised plot whatever the ground is like, to try the carrying of soil (the test runs).</summary>
    public void TryPlot(TownData town)
    {
        var map = new LandMap(town.Center.X, town.Center.Z, Radius);
        map.Build(new GameLandSource(api.World.BlockAccessor));
        RaisePlot(town, map, Planned(town));
    }

    public void Run(TownData town)
    {
        if (town.Layout is not { Valid: true }) return;
        AddStreets(town);
        var data = town.Layout;
        int people = town.Mouths;
        var layout = TownLayout.FromData(data);
        var plan = new List<Rect> { layout.Square };
        plan.AddRange(layout.RoadArms);
        plan.AddRange(layout.Lots.Select(l => l.Area));
        if (layout.Civic is { } civic) plan.Add(civic);

        var yards = Districts.For(layout);
        bool InAYard(WorkArea a) => yards[a.Job].Any(y => y.X == a.MinX && y.Z == a.MinZ && y.Width == a.Width && y.Depth == a.Depth);
        // An area of the town's own that lies away from the plan is given up and picked again
        var far = AreaPlanner.Planned.SelectMany(j => WorkAreas.Pair(town.Markers, j).areas)
            .Where(a => a.Planned && !InAYard(a) && AreaPlanner.Gap(new Rect(a.MinX, a.MinZ, a.Width, a.Depth), plan) > (a.Job == WorkAreas.Digging ? AreaPlanner.FarGap : AreaPlanner.MaxGap)).ToList();
        foreach (var a in far)
        {
            town.Markers.RemoveAll(m => m.Planned && m.Job == a.Job && (m.Pos.Equals(a.CornerA) || m.Pos.Equals(a.CornerB)));
            api.Logger.Notification("[VintageTowns] {0} gave up its {1} area at {2}: {3} blocks from the plan", town.Name, a.Job, a,
                AreaPlanner.Gap(new Rect(a.MinX, a.MinZ, a.Width, a.Depth), plan));
        }
        if (far.Count > 0) onChanged(town);
        var have = AreaPlanner.Planned.ToDictionary(j => j, j => town.Markers.Where(m => m.Planned && m.Job == j).Select(m => m.Area).Distinct().Count());
        int marked = WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas.Where(a => !a.Planned).Sum(a => a.Width * a.Depth);
        // Fields and pits set aside but not yet started move into their yards (decision 522)
        var stray = new[] { WorkAreas.Farm, WorkAreas.Digging }.SelectMany(j => WorkAreas.Pair(town.Markers, j).areas)
            .Where(a => a.Planned && !InAYard(a) && Untouched(a)).ToList();
        if (stray.Count == 0 && AreaPlanner.Planned.All(j => have[j] >= AreaPlanner.Quota(j, people, marked))) return;
        long now = api.World.ElapsedMilliseconds;
        if (looked.TryGetValue(town.Id, out var last) && last.people == people && now - last.at < RetryMs) return;
        looked[town.Id] = (now, people);

        var taken = plan.ToList();
        taken.Add(Districts.KilnYard(layout));
        taken.AddRange(town.Built.Append(town.Site).Where(b => b != null).Select(b => RectOf(b!.Area)));
        // Old pits are not ground for anything new, marked or not
        taken.AddRange(town.PitStores.Concat(town.PitFields).Concat(town.PitReeds).Select(p => new Rect(p.MinX, p.MinZ, p.MaxX - p.MinX + 1, p.MaxZ - p.MinZ + 1)));
        foreach (var job in WorkAreas.AllJobs)
            taken.AddRange(WorkAreas.Pair(town.Markers, job).areas.Select(a => new Rect(a.MinX, a.MinZ, a.Width, a.Depth)));
        taken.AddRange(town.Quarries.Select(q => new Rect(q.MinX - 3, q.MinZ - 3, q.Size + 6, q.Size + 6)));

        var map = new LandMap(town.Center.X, town.Center.Z, Radius);
        map.Build(new GameLandSource(api.World.BlockAccessor));
        var refused = town.Refused.Select(r => (r.X, r.Z)).ToList();
        foreach (var a in stray)
        {
            // Only when there is a yard to go to, or the town would be left with none
            if (AreaPlanner.InYards(map, a.Job, yards[a.Job], taken, refused) == null) continue;
            town.Markers.RemoveAll(m => m.Planned && m.Job == a.Job && (m.Pos.Equals(a.CornerA) || m.Pos.Equals(a.CornerB)));
            taken.Remove(new Rect(a.MinX, a.MinZ, a.Width, a.Depth));
            have[a.Job]--;
            onChanged(town);
            api.Logger.Notification("[VintageTowns] {0} is moving its {1} area at {2} into a yard", town.Name, a.Job, a);
        }
        var found = AreaPlanner.Plan(map, (town.Center.X, town.Center.Z), taken, have, people, refused, plan, marked, yards);
        foreach (var area in found)
        {
            int id = town.Markers.Count == 0 ? 1 : town.Markers.Max(m => m.Area) + 1;
            int y = area.Level + 1;   // corners stand on the ground, as marker posts do
            town.Markers.Add(new WorkMarker { Job = area.Job, Pos = new BlockCoord(area.Area.X, y, area.Area.Z), Area = id, Planned = true });
            town.Markers.Add(new WorkMarker { Job = area.Job, Pos = new BlockCoord(area.Area.MaxX, y, area.Area.MaxZ), Area = id, Planned = true });
            if (area.Job == WorkAreas.Digging) town.PitDigs[PitPlan.Key(area.Area.X, area.Area.Z)] = 0;
            TownRegistry.Record(town, api.World.Calendar.TotalDays, $"The town set aside a {area.Job} area at {area.Area}.");
            api.Logger.Notification("[VintageTowns] {0} planned a {1} area: {2}", town.Name, area.Job, area.Area);
        }
        if (found.Count > 0) onChanged(town);
        if (have[WorkAreas.Farm] == 0 && AreaPlanner.Quota(WorkAreas.Farm, people, marked) > 0 && found.All(a => a.Job != WorkAreas.Farm)
            && unfielded.Add(town.Id))
            api.Logger.Notification("[VintageTowns] {0} has nowhere for a field. {1}", town.Name, AreaPlanner.WhyNot(map, yards[WorkAreas.Farm], taken));
        // Rocky ground: a plot raised on it, that soil is carried to (decision 633)
        if (have[WorkAreas.Farm] == 0 && AreaPlanner.Quota(WorkAreas.Farm, people, marked) > 0 && found.All(a => a.Job != WorkAreas.Farm))
            RaisePlot(town, map, taken);
        if (have[WorkAreas.Digging] == 0 && AreaPlanner.Quota(WorkAreas.Digging, people) > 0 && found.All(a => a.Job != WorkAreas.Digging)
            && unpitted.Add(town.Id))
            api.Logger.Notification("[VintageTowns] {0} has nowhere to dig. {1}", town.Name, AreaPlanner.WhyNot(map, yards[WorkAreas.Digging], taken));
    }
}
