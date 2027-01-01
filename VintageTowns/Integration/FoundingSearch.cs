using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VintageTowns.Integration;

/// <summary>
/// Founds a town on ground it can live on (decision 645). Where the land asked for has nowhere to grow food or to dig, it loads
/// and looks over land further out, nearest first, and founds the town at the first place that will do.
/// </summary>
public class FoundingSearch
{
    private const int Chunk = 32, AtOnce = 8, Tries = 3;
    private const long WaitMs = 60_000;

    private sealed class Search
    {
        public string Name = "";
        public BlockPos Near = null!;
        public Action<TownData?, string> Done = null!;
        public int Furthest;
        public readonly Queue<(int x, int z)> Stretches = new();
        public (int x, int z) Stretch;
        public (int x, int z)? Chosen, Fallback;
        public bool GaveUp;
        public readonly Queue<(int x, int z)> Columns = new();
        public readonly Dictionary<(int x, int z), long> Loading = new();
        public readonly List<(int x, int z)> Forced = new();
        public readonly HashSet<(int x, int z)> Noted = new();
        public readonly SampledLand Land = new();
        public Func<int, int, bool> Allowed = (_, _) => true;
    }

    private readonly ICoreServerAPI api;
    private readonly VintageTownsModSystem mod;
    private readonly TownKeeper keeper;
    private readonly List<Search> searches = new();

    public FoundingSearch(ICoreServerAPI api, VintageTownsModSystem mod, TownKeeper keeper)
    {
        this.api = api;
        this.mod = mod;
        this.keeper = keeper;
        api.Event.RegisterGameTickListener(_ => Run(), 250);
    }

    public bool Looking(string name) => searches.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private int People => Math.Clamp(mod.Config.Founders, 1, 12);

    /// <summary>
    /// Founds the town at once where the land in memory will do, and returns what came of it. Otherwise starts looking further
    /// out and returns null; <paramref name="done"/> is told when that is over.
    /// </summary>
    public (TownData? town, string note)? Found(string name, BlockPos near, Action<TownData?, string> done, int atLeast = 0, Func<int, int, bool>? allowed = null)
    {
        allowed ??= (_, _) => true;
        int furthest = Math.Max(atLeast, Math.Clamp(mod.Config.FoundingSearch, 0, 2000));
        if (furthest == 0) return Commands.Found(api, mod, mod.Towns, name, near);
        var live = new GameLandSource(api.World.BlockAccessor);
        var wide = new LandMap(near.X, near.Z, TownSite.Reach + TownSite.Timber);
        wide.Build(live);
        foreach (var (x, z) in TownSite.Ranked(wide, near.X, near.Z, Tries))
            if (allowed(x, z) && TownSite.Viable(live, x, z, People, out var fit))
            {
                api.Logger.Notification("[VintageTowns] Founding {0}: {1} will do ({2})", name, new BlockCoord(x, 0, z), fit);
                return Commands.Found(api, mod, mod.Towns, name, near, (x, z));
            }

        var search = new Search { Name = name, Near = near.Copy(), Done = done, Furthest = furthest, Allowed = allowed };
        foreach (var stretch in TownSite.Stretches(near.X, near.Z, furthest)) search.Stretches.Enqueue(stretch);
        searches.Add(search);
        api.Logger.Notification("[VintageTowns] Founding {0}: the ground here will not do; looking up to {1} blocks away", name, furthest);
        Next(search);
        return null;
    }

    private void Run()
    {
        foreach (var search in searches.ToList())
        {
            try { Step(search); }
            catch (Exception e)
            {
                api.Logger.Warning("[VintageTowns] Founding {0} failed: {1}", search.Name, e);
                End(search);
                search.Done(null, "Looking for ground failed; see the server log.");
            }
        }
    }

    private bool Loaded(int cx, int cz) => api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(cx * Chunk + 16, 1, cz * Chunk + 16)) != null;

    /// <summary>Puts the columns within <paramref name="radius"/> blocks of a place on the list to load.</summary>
    private void Want(Search search, int x, int z, int radius, bool keep)
    {
        int maxX = api.WorldManager.MapSizeX / Chunk - 1, maxZ = api.WorldManager.MapSizeZ / Chunk - 1;
        for (int cx = Math.Max(0, (x - radius) / Chunk); cx <= Math.Min(maxX, (x + radius) / Chunk); cx++)
            for (int cz = Math.Max(0, (z - radius) / Chunk); cz <= Math.Min(maxZ, (z + radius) / Chunk); cz++)
                if (keep || !search.Noted.Contains((cx, cz))) search.Columns.Enqueue((cx, cz));
    }

    private void Next(Search search)
    {
        search.Stretch = search.Stretches.Dequeue();
        Want(search, search.Stretch.x, search.Stretch.z, TownSite.Reach + TownSite.Timber, false);
    }

    private void Step(Search search)
    {
        long now = api.World.ElapsedMilliseconds;
        var live = new GameLandSource(api.World.BlockAccessor);
        foreach (var (column, since) in search.Loading.ToList())
        {
            if (Loaded(column.x, column.z)) Note(search, live, column);
            else if (now - since < WaitMs) continue;
            search.Loading.Remove(column);
        }
        while (search.Columns.Count > 0 && search.Loading.Count < AtOnce)
        {
            var column = search.Columns.Dequeue();
            bool keep = search.Chosen != null;
            if (!keep && Loaded(column.x, column.z)) { Note(search, live, column); continue; }
            // The spot picked is held until the town stands on it; the rest is left to the game to unload
            api.WorldManager.LoadChunkColumnPriority(column.x, column.z, new ChunkLoadOptions { KeepLoaded = keep });
            if (keep) search.Forced.Add(column);
            search.Loading[column] = now;
        }
        if (search.Columns.Count > 0 || search.Loading.Count > 0) return;

        if (search.Chosen is { } spot) { Settle(search, spot); return; }
        Judge(search);
    }

    private void Note(Search search, ILandSource live, (int x, int z) column)
    {
        if (!search.Noted.Add(column)) return;
        for (int x = column.x * Chunk; x < column.x * Chunk + Chunk; x++)
            for (int z = column.z * Chunk; z < column.z * Chunk + Chunk; z++)
                search.Land.Note(x, z, live.Sample(x, z));
    }

    /// <summary>Looks over a stretch now loaded, and moves on to the next if nowhere in it will do.</summary>
    private void Judge(Search search)
    {
        var (sx, sz) = search.Stretch;
        var wide = new LandMap(sx, sz, TownSite.Reach + TownSite.Timber);
        wide.Build(search.Land);
        var spots = TownSite.Ranked(wide, sx, sz, Tries).Where(s => search.Allowed(s.x, s.z)).ToList();
        search.Fallback ??= spots.Count > 0 ? spots[0] : (search.Near.X, search.Near.Z);
        string why = "nowhere flat and dry";
        foreach (var (x, z) in spots)
            if (TownSite.Viable(search.Land, x, z, People, out why)) { Choose(search, (x, z)); return; }
        api.Logger.Notification("[VintageTowns] Founding {0}: nothing fit round {1} ({2})", search.Name, new BlockCoord(sx, 0, sz), why);
        if (search.Stretches.Count > 0) { Next(search); return; }
        search.GaveUp = true;
        Choose(search, search.Fallback!.Value);
    }

    private void Choose(Search search, (int x, int z) spot)
    {
        search.Chosen = spot;
        Want(search, spot.x, spot.z, TownSite.AreaRadius, true);
    }

    private void Settle(Search search, (int x, int z) spot)
    {
        var at = new BlockPos(spot.x, api.World.BlockAccessor.GetRainMapHeightAt(spot.x, spot.z) + 1, spot.z);
        var (town, note) = Commands.Found(api, mod, mod.Towns, search.Name, at, spot);
        End(search);
        if (town != null)
        {
            int dx = spot.x - search.Near.X, dz = spot.z - search.Near.Z;
            int far = (int)Math.Round(Math.Sqrt((double)dx * dx + (double)dz * dz));
            note = (search.GaveUp
                ? $" Nowhere within {search.Furthest} blocks could feed a town well, so it was founded on the best ground near where you asked."
                : $" The ground where you asked would not do, so it was founded {far} blocks {Direction(dx, dz)} of there, at {town.Center}.") + note;
            api.Logger.Notification("[VintageTowns] Founding {0}:{1}", search.Name, note);
        }
        search.Done(town, note);
    }

    private void End(Search search)
    {
        searches.Remove(search);
        foreach (var (x, z) in search.Forced) keeper.LetGoUnlessHeld(x, z);
    }

    /// <summary>Which way that is; north is toward smaller z.</summary>
    private static string Direction(int dx, int dz)
    {
        string ns = Math.Abs(dz) * 2 < Math.Abs(dx) ? "" : dz < 0 ? "north" : "south";
        string ew = Math.Abs(dx) * 2 < Math.Abs(dz) ? "" : dx < 0 ? "west" : "east";
        return ns.Length == 0 ? ew : ew.Length == 0 ? ns : ns + "-" + ew;
    }
}
