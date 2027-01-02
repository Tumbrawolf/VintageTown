using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>A town stakes its own next building once the last is finished and food is not short (decision 502).</summary>
public class AutoBuild
{
    private readonly ICoreServerAPI api;
    private readonly VintageTownsModSystem mod;
    /// <summary>Why each thing could not be staked, so it is logged once and not every minute.</summary>
    private readonly Dictionary<string, string> refused = new();

    public AutoBuild(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        this.api = api;
        this.mod = mod;
    }

    public void Run(TownData town)
    {
        if (mod.Stakes == null || mod.SiteWork is not { } siteWork || town.Layout is not { Valid: true } || town.Npcs.Count == 0) return;
        double today = api.World.Calendar.TotalDays;
        if (town.Rallying || today < town.BuildHoldUntil || town.BuildUp != 0) return;   // a town still being given built is left to that
        var ba = api.World.BlockAccessor;
        // Mending, and anything set aside half built, comes before anything new
        siteWork.CheckRepairs(town, true);
        if (town.Site is { } now)
        {
            bool loaded = new Core.Layout.Rect(now.Area.X, now.Area.Z, now.Area.Width, now.Area.Depth) is var r
                && Footprint.Corners(r).All(c => ba.GetChunkAtBlockPos(new BlockPos(c.x, now.Level, c.z)) != null);
            if (!loaded || now.Level == 0 || siteWork.HasWork(town)) return;
        }

        bool dug = town.Cellar != null && CellarWork.Next(ba, town).stage is CellarWork.Stage.Done or CellarWork.Stage.Container;
        foreach (var key in BuildOrder.Wanted(town, dug))
        {
            var before = town.Site;
            string said = key == BuildOrder.Cellar ? CellarWork.Stake(api, town) : mod.Stakes.Set(town, Design.Of(key));
            bool staked = key == BuildOrder.Cellar ? town.Cellar != null : town.Site != before;
            string id = $"{town.Id}:{key}";
            if (staked)
            {
                refused.Remove(id);
                string name = key == BuildOrder.Cellar ? key : Design.Of(key).Name;
                TownRegistry.Record(town, today, $"The town has staked out its next building: the {name}.");
                api.Logger.Notification("[VintageTowns] {0} staked its own {1}", town.Name, name);
                return;
            }
            if (!refused.TryGetValue(id, out var last) || last != said)
                api.Logger.Notification("[VintageTowns] {0} could not stake its {1}: {2}", town.Name, key, said);
            refused[id] = said;
            // Nowhere left for a house or a shed: the town plans more room
            if (key != Design.Longhouse.Key && key != Design.MemberHut.Key && key != Design.Food.Key && key != BuildOrder.Cellar && !Design.Of(key).IsWork
                && (said.Contains("every lot has a building") || said.Contains("no lot is big enough") || said.Contains("is not free")))
                mod.Areas?.MoreLots(town);
            mod.Complaint(town, "The town", "building", said);
        }
    }
}
