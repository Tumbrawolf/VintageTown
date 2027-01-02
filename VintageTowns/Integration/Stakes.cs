using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>Staking out a building before work starts (decision 408): a stake block at each corner of the footprint.</summary>
public class Stakes
{
    private readonly ICoreServerAPI api;

    public Stakes(ICoreServerAPI api) => this.api = api;

    public string Set(TownData town, Design design)
    {
        var siteWork = api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork;
        var ba = api.World.BlockAccessor;
        if (town.Site is { } now)
        {
            bool loaded = Footprint.Corners(RectOf(now.Area)).All(c => ba.GetChunkAtBlockPos(new BlockPos(c.x, now.Level, c.z)) != null);
            if (!loaded || now.Level == 0 || siteWork?.HasWork(town) != false)
                return $"{town.Name} is still building its {now.Building}. Finish it, or take its stakes up first.\n" + Describe(town);
        }
        if (design == Design.Longhouse && (town.Site?.Building == design.Key || town.Built.Any(b => b.Building == design.Key)))
            return $"{town.Name} already has a longhouse.";
        if (design == Design.Shed && (town.Site?.Building == design.Key || town.Built.Any(b => b.Building == design.Key)))
            return $"{town.Name} already has a storage shed.";
        if (design == Design.Workshop && (town.Site?.Building == design.Key || town.Built.Any(b => b.Building == design.Key)))
            return $"{town.Name} already has a potter's workshop.";
        if (design.IsWork && (town.Site?.Building == design.Key || town.Built.Any(b => b.Building == design.Key)))
            return $"{town.Name} already has a {design.Name}.";
        if (design == Design.Food)
        {
            if (town.Site?.Building == design.Key || town.Built.Any(b => b.Building == design.Key)) return $"{town.Name} already has a food building.";
            if (town.Cellar == null) return $"The food building goes over the cellar. Dig the cellar first.";
            if (CellarWork.Next(ba, town).stage is not (CellarWork.Stage.Done or CellarWork.Stage.Container))
                return $"The cellar is not dug yet: the food building goes up once it is. {CellarWork.Describe(api, town)}";
        }
        if (town.Layout is not { Valid: true } data) return $"{town.Name} has no planned layout. Plan the town layout first.";
        var layout = TownLayout.FromData(data);
        var stake = api.World.GetBlock(new AssetLocation("vintagetowns:workmarker-building"));
        if (stake == null) return "The stake block is missing.";

        // Where it may go: the civic site for the longhouse; for a hut the small lots, then any other, nearest the square first
        var places = new List<(Rect area, Facing faces)>();
        Rect? yard = null;
        if (design == Design.Food)
        {
            // Over the cellar, and on past it one way or another for the kitchen
            var under = town.Cellar!.Value;
            int x = under.X - 1, z = under.Z - 1, more = design.Along - design.Across;
            var lot = layout.Lots.FirstOrDefault(l => l.Area.Contains(under.X + 2, under.Z + 2));
            var facing = lot?.Faces ?? Facing.South;
            var northSouth = facing is Facing.North or Facing.South ? facing : Facing.South;
            var eastWest = facing is Facing.East or Facing.West ? facing : Facing.East;
            var options = new List<(Rect area, Facing faces)>
            {
                (new Rect(x, z, design.Along, design.Across), northSouth), (new Rect(x - more, z, design.Along, design.Across), northSouth),
                (new Rect(x, z, design.Across, design.Along), eastWest), (new Rect(x, z - more, design.Across, design.Along), eastWest),
            };
            if (eastWest == facing) options.Reverse(0, 4);
            places.AddRange(options.Where(o => !layout.RoadArms.Any(a => a.Overlaps(o.area)) && !layout.Square.Overlaps(o.area)));
        }
        else if (design.IsWork)
        {
            if (api.ModLoader.GetModSystem<VintageTownsModSystem>().Areas?.PlotFor(town, design) is not { } plot)
                return $"No free land beside its work fits the {design.Name} yet.";
            places.Add((plot.Building, plot.Faces));
            yard = plot.Yard;
        }
        else if (design == Design.Longhouse)
        {
            if (layout.Civic is not { } civic) return $"{town.Name} has no civic site. Plan the town layout first.";
            places.Add((Footprint.Place(design, civic, layout.CivicFaces), layout.CivicFaces));
        }
        else if (design == Design.MemberHut)
        {
            // On the lot the member paid for
            if (Core.Membership.AwaitingHut(town) is not { } bought) return "No member is waiting for a hut.";
            var facing = (Facing)bought.Faces;
            places.Add((Footprint.Place(design, Core.Membership.RectOf(bought), facing), facing));
        }
        else
        {
            var toward = design == Design.Workshop ? Districts.KilnYard(layout) : layout.Square;
            foreach (var lot in layout.Lots.OrderBy(l => design == Design.Shed || design == Design.Workshop ? 0 : (int)l.Size)   // those two go nearest, whatever the lot
                         .ThenBy(l => l.Cut)   // ground that needs no earth moved first
                         .ThenBy(l => System.Math.Abs(l.Area.MidX - toward.MidX) + System.Math.Abs(l.Area.MidZ - toward.MidZ)))
            {
                var area = Footprint.Place(design, lot.Area, lot.Faces);
                if (area.Width <= lot.Area.Width && area.Depth <= lot.Area.Depth) places.Add((area, lot.Faces));
            }
        }

        var taken = town.Built.Append(town.Site).Where(b => b != null).Select(b => RectOf(b!.Area)).ToList();
        if (design != Design.MemberHut) taken.AddRange(Core.Membership.Lots(town));
        if (design != Design.Food && town.Cellar is { } cellar) taken.Add(new Rect(cellar.X - 1, cellar.Z - 1, Core.Building.Cellar.Outline, Core.Building.Cellar.Outline));
        string why = design == Design.Food ? "there is no room beside the cellar for the kitchen" : "no lot is big enough";
        foreach (var (area, faces) in places)
        {
            if (taken.Any(t => t.Overlaps(area, 1))) { why = "every lot has a building on it"; continue; }
            // Not across water that has no bridge yet: nobody could walk there
            if (layout.Lots.FirstOrDefault(l => l.Area.Contains(area.MidX, area.MidZ)) is { } plot
                && RoadPlan.Way(layout, plot).Any(c => RoadWork.OverWater(ba, c.x, c.z) is { deck: null })) { why = "the bridge on the way there is not built yet"; continue; }
            var spots = new List<BlockPos>();
            foreach (var (x, z) in Footprint.StakeSpots(area))
            {
                var p = new BlockPos(x, 0, z);
                if (ba.GetChunkAtBlockPos(p) == null) { why = "the place is not loaded"; break; }
                p.Y = ba.GetTerrainMapheightAt(p) + 1;
                var there = ba.GetBlock(p);
                if (ba.GetBlock(p, BlockLayersAccess.Fluid).IsLiquid() || !RoadWork.Clearable(there))
                { why = $"the corner at {new BlockCoord(p.X, p.Y, p.Z)} is not free ({there.Code.Path})"; break; }
                spots.Add(p);
            }
            if (spots.Count < 4) continue;
            foreach (var p in spots) ba.SetBlock(stake.BlockId, p);   // every corner is checked before the first stake goes in

            // A plot with a mound: the floor goes at the ground round it, and the whole plot is cleared down to that
            var mound = design == Design.Food || design.IsWork ? null : layout.Lots.FirstOrDefault(l => l.Cut && l.Area.Contains(area.MidX, area.MidZ));
            if (town.Site != null) town.Built.Add(town.Site);
            town.Site = new BuildSiteData
            {
                Building = design.Key,
                Area = new RectData { X = area.X, Z = area.Z, Width = area.Width, Depth = area.Depth },
                Faces = (int)faces,
                Stakes = spots.Select(p => new BlockCoord(p.X, p.Y, p.Z)).ToList(),
                Level = design == Design.Food ? town.Cellar!.Value.Y : mound?.Level ?? 0,   // the food building's floor is the cellar's ceiling
                Yard = yard is { } y ? new RectData { X = y.X, Z = y.Z, Width = y.Width, Depth = y.Depth } : null,
                Cut = mound == null ? null : new RectData { X = mound.Area.X, Z = mound.Area.Z, Width = mound.Area.Width, Depth = mound.Area.Depth },
            };
            siteWork?.Invalidate(town);
            return Describe(town);
        }
        return $"Nothing was staked: {why}.";
    }

    private static Rect RectOf(RectData r) => new(r.X, r.Z, r.Width, r.Depth);

    public string Remove(TownData town)
    {
        if (town.Site == null) return $"{town.Name} has no staked site.";
        var ba = api.World.BlockAccessor;
        foreach (var s in town.Site.Stakes)
        {
            var p = new BlockPos(s.X, s.Y, s.Z);
            if (ba.GetBlock(p).Code is { Domain: "vintagetowns", Path: "workmarker-building" }) ba.SetBlock(0, p);
        }
        town.Site = null;
        town.BuildHoldUntil = api.World.Calendar.TotalDays + BuildOrder.HoldDays;
        api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork?.Invalidate(town);
        return $"Stakes removed. The town will not stake anything itself for {BuildOrder.HoldDays:0} days.";
    }

    public string Describe(TownData town)
    {
        if (town.Site is not { } site) return $"{town.Name} has no staked site.";
        var area = new Rect(site.Area.X, site.Area.Z, site.Area.Width, site.Area.Depth);
        int low = site.Stakes.Count == 0 ? 0 : site.Stakes.Min(s => s.Y), high = site.Stakes.Count == 0 ? 0 : site.Stakes.Max(s => s.Y);
        return $"The {site.Building} is staked out: {Design.Of(site.Building).Across} by {Design.Of(site.Building).Along}, {area}, door to the {((Facing)site.Faces).ToString().ToLowerInvariant()}.\n"
            + "Stakes at " + string.Join("; ", site.Stakes) + ".\n"
            + (high == low ? "The corners are level." : $"The corners differ by {high - low} block(s): the ground is levelled before building.");
    }
}
