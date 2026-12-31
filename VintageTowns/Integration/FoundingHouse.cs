using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// A new town starts with its longhouse already standing (decision 619): the ground is made ready and the house put up at once,
/// as soon as its land is loaded. Whatever cannot be placed stays staked for the builders.
/// </summary>
public static class FoundingHouse
{
    private const int Tries = 10;
    private static readonly Dictionary<string, int> tried = new();

    public static void Run(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        if (!town.LonghouseOwed || mod.Stakes is not { } stakes || mod.SiteWork is null) return;
        var key = Design.Longhouse.Key;
        if (town.Built.Any(b => b.Building == key) || town.Layout is not { Valid: true }) { town.LonghouseOwed = false; return; }
        string said = town.Site == null ? stakes.Set(town, Design.Longhouse) : "";
        if (town.Site is { } site && site.Building == key)
        {
            if (PutUp(api, mod, town) is not { } left) return;   // its land is not all loaded yet
            if (!left)
            {
                town.LonghouseOwed = false;
                TownRegistry.Record(town, api.World.Calendar.TotalDays, "The town starts with its longhouse.");
                api.Logger.Notification("[VintageTowns] {0} starts with its longhouse", town.Name);
                return;
            }
        }
        int n = tried[town.Id] = tried.GetValueOrDefault(town.Id) + 1;
        if (n < Tries) return;
        town.LonghouseOwed = false;
        api.Logger.Notification("[VintageTowns] {0}: the builders are left to finish the longhouse. {1}", town.Name, said);
    }

    /// <summary>Makes the ground ready and puts up the building that is staked. True if anything is left; null if it is not loaded.</summary>
    internal static bool? PutUp(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        if (town.Site is not { } site || mod.SiteWork is not { } work) return null;
        var ba = api.World.BlockAccessor;
        var area = new Rect(site.Area.X, site.Area.Z, site.Area.Width, site.Area.Depth);
        var whole = site.Cut is { } cut ? new Rect(cut.X, cut.Z, cut.Width, cut.Depth) : area;
        foreach (var (x, z) in new[] { (whole.X, whole.Z), (whole.MaxX, whole.Z), (whole.X, whole.MaxZ), (whole.MaxX, whole.MaxZ) })
            if (ba.GetChunkAtBlockPos(new BlockPos(x, 1, z)) == null) return null;
        Block Of(string code) => api.World.GetBlock(new AssetLocation(code))!;
        work.Invalidate(town);
        if (!work.HasWork(town)) return false;
        foreach (var foot in work.TreesInTheWay(town))
            if (mod.Trees?.GetTree(town, foot, false, out _) is { } tree)
                foreach (var part in tree) ba.SetBlock(0, part);
        work.Invalidate(town);
        if (work.Remaining(town).cells.Count > 0 && site.Level != 0) Level(api, town, site, area, whole, Of("game:packeddirt").BlockId);
        work.Invalidate(town);
        foreach (var p in work.Shell(town).walls) work.PlaceWall(town, p, Of("game:rammed-light-plain"));
        work.Invalidate(town);
        foreach (var (p, outward) in work.Shell(town).doors) work.PlaceDoor(town, p, outward, new ItemStack(Of("game:door-crude")));
        work.Invalidate(town);
        foreach (var (p, cell) in work.Top(town).roof) work.PlaceRoof(town, p, cell);
        work.Invalidate(town);
        foreach (var (p, bed) in work.Top(town).beds) work.PlaceBed(town, p, bed);
        work.Invalidate(town);
        work.HasWork(town);   // the first look after the last block takes up the stakes
        return work.HasWork(town);
    }

    /// <summary>Cuts and fills the plot to the floor's height and lays the floor, leaving anything that somebody built.</summary>
    private static void Level(ICoreServerAPI api, TownData town, BuildSiteData site, Rect area, Rect whole, int earth)
    {
        var ba = api.World.BlockAccessor;
        int level = site.Level;
        bool Loose(Block b) => b.Id == 0 || RoadWork.Clearable(b) || CellarWork.Natural(b) || SiteWork.IsTrunk(b);
        var floored = FloorPlan.Cells(area).Concat(site.Yard is { } y ? FloorPlan.Cells(new Rect(y.X, y.Z, y.Width, y.Depth)) : Enumerable.Empty<(int x, int z)>()).ToHashSet();
        foreach (var (x, z) in floored.Concat(FloorPlan.Cells(whole)).Distinct())
        {
            if (town.Cellar is { } k && x == k.X && z == k.Z || WaterBasins.IsBasin(town, x, level, z)) continue;
            var p = new BlockPos(x, level, z);
            for (p.Y = level + 8; p.Y > level; p.Y--)
                if (ba.GetBlock(p).Id != 0 && Loose(ba.GetBlock(p))) ba.SetBlock(0, p);
            if (!floored.Contains((x, z))) continue;
            for (p.Y = level - 1; p.Y >= level - Grounds.Foundation && ba.GetBlock(p).Replaceable >= 6000; p.Y--) ba.SetBlock(earth, p);
            p.Y = level;
            if (Loose(ba.GetBlock(p))) ba.SetBlock(earth, p);
        }
    }
}
