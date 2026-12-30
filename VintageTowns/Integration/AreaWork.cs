using System;
using System.Collections.Generic;
using System.Linq;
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

    public AreaWork(ICoreServerAPI api, Action<TownData> onChanged)
    {
        this.api = api;
        this.onChanged = onChanged;
    }

    private static Rect RectOf(RectData r) => new(r.X, r.Z, r.Width, r.Depth);

    public void Run(TownData town)
    {
        if (town.Layout is not { Valid: true } data) return;
        int people = town.Npcs.Count;
        var layout = TownLayout.FromData(data);
        var plan = new List<Rect> { layout.Square };
        plan.AddRange(layout.RoadArms);
        plan.AddRange(layout.Lots.Select(l => l.Area));
        if (layout.Civic is { } civic) plan.Add(civic);

        // An area of the town's own that lies away from the plan is given up and picked again
        var far = AreaPlanner.Planned.SelectMany(j => WorkAreas.Pair(town.Markers, j).areas)
            .Where(a => a.Planned && AreaPlanner.Gap(new Rect(a.MinX, a.MinZ, a.Width, a.Depth), plan) > AreaPlanner.MaxGap).ToList();
        foreach (var a in far) town.Markers.RemoveAll(m => m.Planned && m.Job == a.Job && (m.Pos.Equals(a.CornerA) || m.Pos.Equals(a.CornerB)));
        if (far.Count > 0) onChanged(town);
        var have = AreaPlanner.Planned.ToDictionary(j => j, j => town.Markers.Where(m => m.Planned && m.Job == j).Select(m => m.Area).Distinct().Count());
        int marked = WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas.Where(a => !a.Planned).Sum(a => a.Width * a.Depth);
        if (AreaPlanner.Planned.All(j => have[j] >= AreaPlanner.Quota(j, people, marked))) return;
        long now = api.World.ElapsedMilliseconds;
        if (looked.TryGetValue(town.Id, out var last) && last.people == people && now - last.at < RetryMs) return;
        looked[town.Id] = (now, people);

        var taken = plan.ToList();
        taken.AddRange(town.Built.Append(town.Site).Where(b => b != null).Select(b => RectOf(b!.Area)));
        // Old pits are not ground for anything new, marked or not
        taken.AddRange(town.PitStores.Concat(town.PitFields).Concat(town.PitReeds).Select(p => new Rect(p.MinX, p.MinZ, p.MaxX - p.MinX + 1, p.MaxZ - p.MinZ + 1)));
        foreach (var job in WorkAreas.AllJobs)
            taken.AddRange(WorkAreas.Pair(town.Markers, job).areas.Select(a => new Rect(a.MinX, a.MinZ, a.Width, a.Depth)));

        var map = new LandMap(town.Center.X, town.Center.Z, Radius);
        map.Build(new GameLandSource(api.World.BlockAccessor));
        var found = AreaPlanner.Plan(map, (town.Center.X, town.Center.Z), taken, have, people, town.Refused.Select(r => (r.X, r.Z)).ToList(), plan, marked);
        foreach (var area in found)
        {
            int id = town.Markers.Count == 0 ? 1 : town.Markers.Max(m => m.Area) + 1;
            int y = area.Level + 1;   // corners stand on the ground, as marker posts do
            town.Markers.Add(new WorkMarker { Job = area.Job, Pos = new BlockCoord(area.Area.X, y, area.Area.Z), Area = id, Planned = true });
            town.Markers.Add(new WorkMarker { Job = area.Job, Pos = new BlockCoord(area.Area.MaxX, y, area.Area.MaxZ), Area = id, Planned = true });
            TownRegistry.Record(town, api.World.Calendar.TotalDays, $"The town set aside a {area.Job} area at {area.Area}.");
            api.Logger.Notification("[VintageTowns] {0} planned a {1} area: {2}", town.Name, area.Job, area.Area);
        }
        if (found.Count > 0) onChanged(town);
    }
}
