using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Keeps each living town's land loaded, so it goes on working with no player near (decision 422): round the centre, its work areas,
/// building site, pile, storage and beds, and the way from the centre to each work area.
/// </summary>
public class TownKeeper
{
    private const int Chunk = 32, AroundCentre = 3, Most = 600, WholeStretch = 400, Detour = 5;

    private readonly ICoreServerAPI api;
    private HashSet<(int x, int z)> held = new();

    public TownKeeper(ICoreServerAPI api) => this.api = api;

    /// <summary>How many chunk columns are being held.</summary>
    public int Held => held.Count;

    public void Run(IEnumerable<TownData> towns)
    {
        var wanted = new HashSet<(int x, int z)>();
        // Where everyone really is: someone past the held land could find no way back, and would stand there for good
        var about = api.World.LoadedEntities.Values.OfType<Entities.EntityTownsperson>().Where(e => e.Alive)
            .ToLookup(e => e.TownId, e => ((int)e.Pos.X, (int)e.Pos.Z));
        foreach (var town in towns.Where(t => t.Npcs.Count > 0 || t.Sleep != null))   // one that emptied asleep is still to be set out
        {
            var mine = ColumnsOf(town, api.World.ElapsedMilliseconds, about[town.Id]);
            if (mine.Count > Most)
                mine = mine.OrderBy(c => Math.Abs(c.x - town.Center.X / Chunk) + Math.Abs(c.z - town.Center.Z / Chunk)).Take(Most).ToHashSet();
            wanted.UnionWith(mine);
        }

        foreach (var (x, z) in wanted)
            if (!held.Contains((x, z))) api.WorldManager.LoadChunkColumnPriority(x, z, new ChunkLoadOptions { KeepLoaded = true });
        foreach (var (x, z) in held)
            if (!wanted.Contains((x, z))) LetGo(x, z);
        if (wanted.Count != held.Count) api.Logger.Notification("[VintageTowns] Holding {0} chunk column(s) loaded for the towns", wanted.Count);
        held = wanted;
    }

    /// <summary>Lets go a column someone else had held for a while, unless a town wants it.</summary>
    public void LetGoUnlessHeld(int x, int z)
    {
        if (!held.Contains((x, z))) LetGo(x, z);
    }

    private bool warned;

    /// <summary>
    /// Stops holding a column and leaves unloading to the game, which spares land near a player and saves it first (decision 459).
    /// The mod API's UnloadChunkColumn does neither: it left holes in the world round the player.
    /// </summary>
    private void LetGo(int x, int z)
    {
        var release = api.World.GetType().GetMethod("RemoveChunkColumnFromForceLoadedList");
        if (release != null) release.Invoke(api.World, new object[] { api.WorldManager.MapChunkIndex2D(x, z) });
        else if (!warned)
        {
            warned = true;   // held until the game closes: wasteful, but nothing is lost
            api.Logger.Warning("[VintageTowns] Cannot release held chunk columns in this game version");
        }
    }

    private static HashSet<(int x, int z)> ColumnsOf(TownData town, long now, IEnumerable<(int x, int z)> about)
    {
        var columns = new HashSet<(int, int)>();
        void Box(int x1, int z1, int x2, int z2, int margin)
        {
            for (int x = Math.Min(x1, x2) / Chunk - margin; x <= Math.Max(x1, x2) / Chunk + margin; x++)
                for (int z = Math.Min(z1, z2) / Chunk - margin; z <= Math.Max(z1, z2) / Chunk + margin; z++)
                    if (x >= 0 && z >= 0) columns.Add((x, z));
        }
        var centre = town.Center;
        // The way to somewhere: boxes of one chunk either side, stepped along the line
        void Way(int toX, int toZ)
        {
            int steps = Math.Max(1, Math.Max(Math.Abs(toX - centre.X), Math.Abs(toZ - centre.Z)) / Chunk);
            for (int i = 0; i <= steps; i++)
            {
                int x = centre.X + (toX - centre.X) * i / steps, z = centre.Z + (toZ - centre.Z) * i / steps;
                Box(x, z, x, z, 1);
            }
        }

        Box(centre.X, centre.Z, centre.X, centre.Z, Math.Max(AroundCentre, (SupplyLog.Edge(town) + Chunk - 1) / Chunk));
        foreach (var (x, z) in about)
        {
            int off = Math.Max(Math.Abs(x - centre.X), Math.Abs(z - centre.Z));
            if (off <= AroundCentre * Chunk) continue;
            // The whole stretch between and some round it, since the walk back may go a long way round; very far out, a way only
            if (off <= WholeStretch) Box(centre.X, centre.Z, x, z, Detour);
            else { Box(x, z, x, z, 1); Way(x, z); }
        }
        // Further land only while somebody is out on it or bound for it, and the way there (decision 539)
        foreach (var (x, z, until) in town.Heading.Values)
            if (until > now) { Box(x, z, x, z, 1); Way(x, z); }
        foreach (var npc in town.Npcs.Where(n => n.OutX != 0 || n.OutZ != 0))
        {
            Box(npc.OutX, npc.OutZ, npc.OutX, npc.OutZ, 1);
            Way(npc.OutX, npc.OutZ);
        }
        foreach (var job in WorkAreas.AllJobs.Append(WorkAreas.Forestry).Distinct())
            foreach (var area in WorkAreas.Pair(town.Markers, job).areas)
            {
                Box(area.MinX, area.MinZ, area.MaxX, area.MaxZ, 1);
                Way((area.MinX + area.MaxX) / 2, (area.MinZ + area.MaxZ) / 2);
            }
        var places = town.Holdings.Concat(town.Beds).Concat(town.Markers.Select(m => m.Pos)).ToList();
        if (town.Pile != null) places.Add(town.Pile.Chest);
        foreach (var at in places) { Box(at.X, at.Z, at.X, at.Z, 0); Way(at.X, at.Z); }
        if (town.Site is { } site) Box(site.Area.X, site.Area.Z, site.Area.X + site.Area.Width, site.Area.Z + site.Area.Depth, 1);
        foreach (var b in town.Built)   // work buildings stand out by their work
        {
            Box(b.Area.X, b.Area.Z, b.Area.X + b.Area.Width, b.Area.Z + b.Area.Depth, 1);
            Way(b.Area.X + b.Area.Width / 2, b.Area.Z + b.Area.Depth / 2);
        }
        if (town.Sleep is { } sleep && (sleep.Waking || sleep.Staking))   // what is to be made to match as it wakes (decision 663)
        {
            foreach (var tree in sleep.Trees) Box(tree.X, tree.Z, tree.X, tree.Z, 0);
            foreach (var plot in sleep.Plots) Box(plot.X, plot.Z, plot.X, plot.Z, 0);
            foreach (var dig in sleep.Digs.Concat(sleep.Mines)) Box(dig.X, dig.Z, dig.X, dig.Z, 0);
            foreach (var piece in sleep.Pieces.Concat(sleep.Cellar).Concat(sleep.Roads)) Box(piece.X, piece.Z, piece.X, piece.Z, 0);
            foreach (var barrel in sleep.Barrels) Box(barrel.X, barrel.Z, barrel.X, barrel.Z, 0);
            foreach (var hive in sleep.Hives) Box(hive.X, hive.Z, hive.X, hive.Z, 0);
        }
        foreach (var npc in town.Npcs.Where(n => n.Away))   // under those away exploring, and ahead of them
        {
            Box(npc.AwayX, npc.AwayZ, npc.AwayX, npc.AwayZ, 2);
            Box(npc.AheadX, npc.AheadZ, npc.AheadX, npc.AheadZ, 2);
        }
        return columns;
    }
}
