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

    public string Set(TownData town)
    {
        if (town.Site != null) return $"{town.Name} already has a staked site. Remove it first.\n" + Describe(town);
        if (town.Layout is not { Valid: true } data || TownLayout.FromData(data) is not { Civic: { } civic } layout)
            return $"{town.Name} has no civic site. Plan the town layout first.";
        var stake = api.World.GetBlock(new AssetLocation("vintagetowns:workmarker-building"));
        if (stake == null) return "The stake block is missing.";

        var ba = api.World.BlockAccessor;
        var area = Footprint.Longhouse(civic, layout.CivicFaces);
        var spots = new List<BlockPos>();
        foreach (var (x, z) in Footprint.StakeSpots(area))
        {
            var p = new BlockPos(x, 0, z);
            if (ba.GetChunkAtBlockPos(p) == null) return "The civic site is not loaded. Stand nearer to it.";
            p.Y = ba.GetTerrainMapheightAt(p) + 1;
            var there = ba.GetBlock(p);
            if (ba.GetBlock(p, BlockLayersAccess.Fluid).IsLiquid() || (there.Id != 0 && there.Replaceable < 6000))
                return $"The corner at {new BlockCoord(p.X, p.Y, p.Z)} is not free ({there.Code.Path}). Nothing was staked.";
            spots.Add(p);
        }
        foreach (var p in spots) ba.SetBlock(stake.BlockId, p);   // every corner is checked before the first stake goes in

        town.Site = new BuildSiteData
        {
            Area = new RectData { X = area.X, Z = area.Z, Width = area.Width, Depth = area.Depth },
            Faces = (int)layout.CivicFaces,
            Stakes = spots.Select(p => new BlockCoord(p.X, p.Y, p.Z)).ToList(),
        };
        return Describe(town);
    }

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
        api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork?.Invalidate(town);
        return "Stakes removed.";
    }

    public string Describe(TownData town)
    {
        if (town.Site is not { } site) return $"{town.Name} has no staked site.";
        var area = new Rect(site.Area.X, site.Area.Z, site.Area.Width, site.Area.Depth);
        int low = site.Stakes.Count == 0 ? 0 : site.Stakes.Min(s => s.Y), high = site.Stakes.Count == 0 ? 0 : site.Stakes.Max(s => s.Y);
        return $"The {site.Building} is staked out: {Footprint.LonghouseWidth} by {Footprint.LonghouseLength}, {area}, door to the {((Facing)site.Faces).ToString().ToLowerInvariant()}.\n"
            + "Stakes at " + string.Join("; ", site.Stakes) + ".\n"
            + (high == low ? "The corners are level." : $"The corners differ by {high - low} block(s): the ground is levelled before building.");
    }
}
