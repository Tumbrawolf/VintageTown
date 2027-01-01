using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// What there is to gather round a town. Land not yet looked over is loaded just long enough to note what lies on it, then let
/// go; it is loaded again when somebody sets out for it (decision 539). A town short of food, sticks or room looks further out.
/// </summary>
public partial class GatherFinder
{
    private const int Chunk = SupplyLog.Column, PerColumn = 8, ColumnsATime = 6, ScansAtOnce = 4, PastEdge = 100;
    private const double ScanAgainDays = 9;
    private const long AgainMs = 2 * 60_000, FarHeldMs = 30 * 60_000, RoundAgainMs = 20_000, HeadingMs = 5 * 60_000, ScanWaitMs = 60_000;

    private sealed record Column(long AtMs, List<(GatherKind kind, BlockPos pos)> Spots, List<BlockPos> Reeds);
    private sealed record Round(long AtMs, int Reach, List<(GatherKind, BlockPos)> Spots, List<BlockPos> Reeds);

    private readonly Dictionary<(int x, int z), Column> columns = new();
    private readonly Dictionary<string, Round> rounds = new();
    private readonly Dictionary<string, long> farUntil = new();
    private readonly Dictionary<int, GatherKind?> kinds = new();   // asked once a block type: the land is large
    private readonly Dictionary<(int x, int z), long> scanning = new();

    /// <summary>How far the town looks just now. Once it has been short it keeps looking far for a while.</summary>
    public void SetReach(TownData town, int far)
    {
        long now = api.World.ElapsedMilliseconds;
        if (town.Rallying || SticksHeld(town) < Bootstrap.SticksWanted || ChestMaker.StoreShort(api.World, town)) farUntil[town.Id] = now + FarHeldMs;
        int usual = SupplyLog.Edge(town) + PastEdge;
        town.SupplyReach = farUntil.TryGetValue(town.Id, out var until) && until > now ? Math.Max(usual, far) : usual;
    }

    private bool Loaded(int cx, int cz, int y) => api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(cx * Chunk + 16, y, cz * Chunk + 16)) != null;

    private const int FarAtOnce = 4;
    private readonly Dictionary<(string town, int x, int z), long> farScanning = new();
    private readonly Dictionary<string, (long since, List<(int x, int z)> columns)> farRounds = new();

    /// <summary>
    /// A new town looks over the land far round it, once, so that it starts knowing where things are (decision 607). Each column is
    /// loaded just long enough to note it; how far it has got is saved with the town.
    /// </summary>
    private void SurveyFar(TownData town, int radius)
    {
        long now = api.World.ElapsedMilliseconds;
        if (!farRounds.TryGetValue(town.Id, out var far)) farRounds[town.Id] = far = (now, ColumnsWithin(town, radius).ToList());
        foreach (var key in farScanning.Where(s => now - s.Value > ScanWaitMs).Select(s => s.Key).ToList()) farScanning.Remove(key);

        while (town.FarSurveyNext < far.columns.Count && farScanning.Count(s => s.Key.town == town.Id) < FarAtOnce)
        {
            var (x, z) = far.columns[town.FarSurveyNext++];
            if (Loaded(x, z, town.Center.Y)) { LookAt(town, x, z, true); continue; }
            farScanning[(town.Id, x, z)] = now;
            api.WorldManager.LoadChunkColumnPriority(x, z, new Vintagestory.API.Server.ChunkLoadOptions
            {
                OnLoaded = () => { farScanning.Remove((town.Id, x, z)); LookAt(town, x, z, true); },
            });
        }

        if (town.FarSurveyNext < far.columns.Count || farScanning.Any(s => s.Key.town == town.Id)) return;
        town.FarSurveyOwed = false;
        farRounds.Remove(town.Id);
        string known = string.Join(", ", town.Finds.GroupBy(f => f.Kind).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}"));
        api.Logger.Notification("[VintageTowns] {0} has looked over the land {1} blocks round ({2} columns, {3} s). It knows of: {4}",
            town.Name, radius, far.columns.Count, (now - far.since) / 1000, known.Length == 0 ? "nothing" : known);
        TownRegistry.Record(town, api.World.Calendar.TotalDays, $"The town knows the land {radius} blocks round.");
    }

    /// <summary>Looks over a few more columns of the town's land: those in memory, and then some nobody has seen.</summary>
    public void Survey(TownData town, int farRadius = 0)
    {
        if (town.Npcs.Count == 0) return;
        if (town.FarSurveyOwed) SurveyFar(town, Math.Clamp(farRadius, 0, 800));
        long now = api.World.ElapsedMilliseconds;
        double day = api.World.Calendar.TotalDays;
        var within = ColumnsWithin(town).ToList();

        int done = 0;
        foreach (var (x, z) in within)
        {
            if (columns.TryGetValue((x, z), out var old) && now - old.AtMs < AgainMs) continue;
            if (LookAt(town, x, z) && ++done >= ColumnsATime) break;
        }

        foreach (var key in scanning.Where(s => now - s.Value > ScanWaitMs).Select(s => s.Key).ToList()) scanning.Remove(key);
        foreach (var (x, z) in within)
        {
            if (scanning.Count >= ScansAtOnce) break;
            if (scanning.ContainsKey((x, z)) || town.Surveyed.TryGetValue(SupplyLog.Key(x, z), out double seen) && day - seen < ScanAgainDays || Loaded(x, z, town.Center.Y)) continue;
            scanning[(x, z)] = now;
            Fetch(town, x, z);
        }
    }

    /// <summary>Loads a column, looks it over and leaves it to the game to unload.</summary>
    private void Fetch(TownData town, int x, int z)
    {
        columns.Remove((x, z));
        api.WorldManager.LoadChunkColumnPriority(x, z, new Vintagestory.API.Server.ChunkLoadOptions
        {
            OnLoaded = () => { scanning.Remove((x, z)); LookAt(town, x, z); },
        });
    }

    /// <summary>
    /// Loads one column for a sleeping town's scout or prospector (decision 672) and writes down what is there: a scout what can be
    /// seen, a prospector the ores in the rock and, with a pick, a reading of the ground. Gives the count of places new to the town.
    /// </summary>
    public void Scout(TownData town, int x, int z, bool prospecting, bool pick, Action<List<TownFind>, int> done)
    {
        void See()
        {
            var seen = new List<TownFind>();
            var ba = api.World.BlockAccessor;
            var notes = new LandNotes();
            double day = api.World.Calendar.TotalDays;
            if (Look(x, z, town.Center.Y, api.World.ElapsedMilliseconds, notes) is not { } column) { done(seen, 0); return; }
            columns[(x, z)] = column;
            if (!prospecting) seen.AddRange(notes.Finds(town.Center, day));
            else
            {
                var here = new Dictionary<string, (BlockCoord pos, int count)>();
                int mid = ba.GetTerrainMapheightAt(new BlockPos(x * Chunk + 16, 1, z * Chunk + 16));
                MineWork.OresIn(ba, new BlockPos(x * Chunk, 1, z * Chunk), new BlockPos(x * Chunk + Chunk - 1, mid + 8, z * Chunk + Chunk - 1), (block, bx, by, bz) =>
                {
                    if (Exploration.ProspectorNotes(block.Code.Path) is not { } kind) return;
                    var pos = new BlockCoord(bx, by, bz);
                    here[kind] = !here.TryGetValue(kind, out var old) ? (pos, 1) : (by > old.pos.Y ? pos : old.pos, old.count + 1);
                });
                seen.AddRange(here.Select(h => new TownFind { Kind = h.Key, Pos = h.Value.pos, Count = h.Value.count, Day = day }));
                var at = new BlockPos(x * Chunk + 16, mid, z * Chunk + 16);
                if (pick)
                    foreach (var (ore, factor) in ProspectWork.Read(api.World, at))
                        seen.Add(new TownFind { Kind = ore + Prospecting.Reading, Pos = new BlockCoord(at.X, at.Y, at.Z), Count = Prospecting.Level(factor), Rock = ProspectWork.Rock(ba, at.X, at.Z), Day = day });
            }
            int fresh = seen.Count(f => Exploration.Learn(town.Finds, f));
            done(seen, fresh);
        }
        if (Loaded(x, z, town.Center.Y)) { See(); return; }
        api.WorldManager.LoadChunkColumnPriority(x, z, new Vintagestory.API.Server.ChunkLoadOptions { OnLoaded = See });
    }

    /// <summary>Looks over a column that is in memory and writes down what it holds. False when it isn't.</summary>
    private bool LookAt(TownData town, int x, int z, bool noteAll = false)
    {
        var notes = noteAll ? new LandNotes() : null;
        if (Look(x, z, town.Center.Y, api.World.ElapsedMilliseconds, notes) is not { } column) return false;
        foreach (var find in notes?.Finds(town.Center, api.World.Calendar.TotalDays) ?? Enumerable.Empty<TownFind>())
            Exploration.LearnSurveyed(town.Finds, find, town.Center);
        columns[(x, z)] = column;
        var ba = api.World.BlockAccessor;
        SupplyLog.Record(town, x, z,
            column.Spots.Where(s => s.kind != GatherKind.Reeds).Select(s => (NoteOf(s.kind, ba.GetBlock(s.pos)), s.pos.X, s.pos.Z))
                .Concat(column.Reeds.Select(p => (SupplyKind.Reeds, p.X, p.Z))),
            api.World.Calendar.TotalDays);
        rounds.Remove(town.Id);
        return true;
    }

    private static SupplyKind NoteOf(GatherKind kind, Block block) => kind switch
    {
        GatherKind.Berries => SupplyKind.Berries,
        GatherKind.Mushroom => SupplyKind.Mushroom,
        GatherKind.Grass => SupplyKind.Grass,
        GatherKind.WildCrop => SupplyKind.WildCrop,
        GatherKind.Branch => SupplyKind.Branches,
        GatherKind.Reeds => SupplyKind.Reeds,
        GatherKind.Tule => SupplyKind.Tule,
        _ => block.Code.Path.StartsWith("loosestick") ? SupplyKind.Sticks : block.Code.Path.StartsWith("looseflint") ? SupplyKind.Flint : SupplyKind.Stones,
    };

    /// <summary>Keeps the land at a target loaded while somebody is bound for it.</summary>
    public void Bound(TownData town, string who, BlockPos at) => town.Heading[who] = (at.X, at.Z, api.World.ElapsedMilliseconds + HeadingMs);

    /// <summary>
    /// Sends someone to where one of these was noted, when none is to hand. Returns what they are doing about it, or null when
    /// nowhere is known. A place that has nothing to give once there is left alone until tomorrow.
    /// </summary>
    public string? Seek(TownData town, string who, SupplyKind[] wanted, Vec3d from)
    {
        double day = api.World.Calendar.TotalDays;
        for (int tried = 0; tried < 4; tried++)
        {
            if (SupplyLog.Nearest(town, town.SupplyReach, wanted.Contains, day, (int)from.X, (int)from.Z) is not { } note) return null;
            int x = note.X / Chunk, z = note.Z / Chunk;
            Bound(town, who, new BlockPos(note.X, town.Center.Y, note.Z));
            string going = $"making ready to go out for {note.Kind.ToString().ToLowerInvariant()} at {new BlockCoord(note.X, town.Center.Y, note.Z)}";
            if (!Loaded(x, z, town.Center.Y)) { Fetch(town, x, z); return going; }
            if (!columns.ContainsKey((x, z))) { LookAt(town, x, z); return going; }
            note.SkipUntil = day + 1;   // it has been looked over as it is now, and nothing there will do
        }
        return null;
    }

    /// <summary>Whether reeds are to be had anywhere the town knows of.</summary>
    public bool ReedsKnown(TownData town) =>
        ReedsNear(town).Count > 0 || SupplyLog.Nearest(town, town.SupplyReach, k => k == SupplyKind.Reeds, api.World.Calendar.TotalDays, town.Center.X, town.Center.Z) != null;

    private IEnumerable<(int x, int z)> ColumnsWithin(TownData town) => ColumnsWithin(town, town.SupplyReach);

    private IEnumerable<(int x, int z)> ColumnsWithin(TownData town, int reach)
    {
        var at = town.Center;
        var all = new List<(int x, int z)>();
        for (int x = Math.Max(0, (at.X - reach) / Chunk); x <= (at.X + reach) / Chunk; x++)
            for (int z = Math.Max(0, (at.Z - reach) / Chunk); z <= (at.Z + reach) / Chunk; z++)
                all.Add((x, z));
        return all.OrderBy(c => Math.Abs(c.x * Chunk + 16 - at.X) + Math.Abs(c.z * Chunk + 16 - at.Z));
    }

    private Column? Look(int cx, int cz, int townY, long now, LandNotes? notes = null)
    {
        var ba = api.World.BlockAccessor;
        int x0 = cx * Chunk, z0 = cz * Chunk;
        if (ba.GetChunkAtBlockPos(new BlockPos(x0 + 16, townY, z0 + 16)) == null) return null;

        int low = int.MaxValue, high = 0;
        for (int x = x0; x < x0 + Chunk; x += 4)
            for (int z = z0; z < z0 + Chunk; z += 4)
            {
                int h = ba.GetTerrainMapheightAt(new BlockPos(x, townY, z));
                low = Math.Min(low, h);
                high = Math.Max(high, h);
            }

        var spots = new List<(GatherKind, BlockPos)>();
        var reeds = new List<BlockPos>();
        var count = new Dictionary<SupplyKind, int>();
        var branches = new HashSet<(int, int)>();
        ba.WalkBlocks(new BlockPos(x0, Math.Max(1, low - 6), z0), new BlockPos(x0 + Chunk - 1, high + 24, z0 + Chunk - 1),
            (block, x, y, z) =>
            {
                if (block.Id == 0) return;
                if (notes != null && block.Code?.Path is { } seen) notes.See(seen, x, y, z);
                if (!kinds.TryGetValue(block.Id, out var kind)) kinds[block.Id] = kind = Kind(block);
                if (kind is not { } k) return;
                var path = block.Code!.Path;
                if (k == GatherKind.Reeds && reeds.Count < PerColumn && (path.StartsWith("tallplant-coopersreed-") || path.StartsWith("tallplant-papyrus-")))
                    reeds.Add(new BlockPos(x, y, z));
                var noted = NoteOf(k, block);
                if (count.GetValueOrDefault(noted) >= PerColumn) return;
                var pos = new BlockPos(x, y, z);
                // Crops on farmland are somebody's field; a branch only counts if it can be reached from the ground
                if (k == GatherKind.WildCrop && ba.GetBlock(pos.DownCopy()) is BlockFarmland) return;
                if (k == GatherKind.Branch && (branches.Contains((x, z)) || StandUnder(ba, pos) == null || !branches.Add((x, z)))) return;
                count[noted] = count.GetValueOrDefault(noted) + 1;
                spots.Add((k, pos));
            });
        return new Column(now, spots, reeds);
    }

    /// <summary>Everything found within the town's reach, off all it has planned or built.</summary>
    private Round Around(TownData town)
    {
        long now = api.World.ElapsedMilliseconds;
        if (rounds.TryGetValue(town.Id, out var c) && now - c.AtMs < RoundAgainMs && c.Reach == town.SupplyReach) return c;
        var keepOff = town.Built.Append(town.Site).Where(b => b != null).Select(b => new Core.Layout.Rect(b!.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth)).ToList();
        foreach (var job in new[] { WorkAreas.Farm, WorkAreas.Digging, WorkAreas.Storage })
            keepOff.AddRange(WorkAreas.Pair(town.Markers, job).areas.Select(a => new Core.Layout.Rect(a.MinX, a.MinZ, a.Width, a.Depth)));
        keepOff.AddRange(town.PitStores.Concat(town.PitFields).Concat(town.PitReeds).Select(p => new Core.Layout.Rect(p.MinX, p.MinZ, p.MaxX - p.MinX + 1, p.MaxZ - p.MinZ + 1)));
        keepOff.AddRange(town.Quarries.Select(q => new Core.Layout.Rect(q.MinX, q.MinZ, q.Size, q.Size)));
        keepOff.AddRange(town.Yards.Select(y => new Core.Layout.Rect(y.MinX, y.MinZ, Spoil.Width, Spoil.YardDeep)));
        if (town.Layout is { Valid: true } data)
        {
            var layout = Core.Layout.TownLayout.FromData(data);
            keepOff.Add(layout.Square);
            keepOff.AddRange(layout.RoadArms);
        }
        bool Within(BlockPos p) => Math.Max(Math.Abs(p.X - town.Center.X), Math.Abs(p.Z - town.Center.Z)) <= town.SupplyReach;
        var surveyed = ColumnsWithin(town).Where(k => columns.ContainsKey(k) && Loaded(k.x, k.z, town.Center.Y)).Select(k => columns[k]).ToList();
        var round = new Round(now, town.SupplyReach,
            surveyed.SelectMany(s => s.Spots).Where(s => Within(s.pos) && !keepOff.Any(r => r.Contains(s.pos.X, s.pos.Z))).Select(s => (s.kind, s.pos)).ToList(),
            surveyed.SelectMany(s => s.Reeds).Where(Within).ToList());
        rounds[town.Id] = round;
        return round;
    }

    private List<(GatherKind, BlockPos)> RingSpots(TownData town) => Around(town).Spots;

    /// <summary>Cattails and papyrus within the town's reach.</summary>
    public List<BlockPos> ReedsNear(TownData town) => Around(town).Reeds;

    /// <summary>Sticks the town has, stored or in someone's bag.</summary>
    private int SticksHeld(TownData town)
    {
        static bool Stick(ItemStack? s) => s?.Collectible?.Code?.Path == "stick";
        int held = 0;
        foreach (var at in town.Holdings)
            if (TownStorage.Inventory(api.World, at) is { } inv)
                held += inv.Where(s => Stick(s.Itemstack)).Sum(s => s.StackSize);
        return held + api.World.LoadedEntities.Values.OfType<EntityTownsperson>()
            .Where(e => e.TownId == town.Id && e.Alive && e.Carry != null)
            .Sum(e => e.Carry!.Where(s => Stick(s.Itemstack)).Sum(s => s.StackSize));
    }

    /// <summary>Sticks on the ground within reach; those caught up in leaves are out of it.</summary>
    private IEnumerable<EntityItem> LyingSticks(TownData town) =>
        api.World.GetEntitiesAround(new Vec3d(town.Center.X, town.Center.Y, town.Center.Z), town.SupplyReach, 40,
                e => e is EntityItem { Alive: true } i && i.Itemstack?.Collectible?.Code?.Path == "stick")
            .OfType<EntityItem>()
            .Where(e => api.World.BlockAccessor.GetBlock(e.Pos.AsBlockPos.DownCopy()).BlockMaterial != EnumBlockMaterial.Leaves);

    /// <summary>What there is within reach of the town, for the log.</summary>
    public string Describe(TownData town)
    {
        var spots = RingSpots(town).GroupBy(s => s.Item1).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}");
        return $"within {town.SupplyReach}: {string.Join(", ", spots)}; {ReedsNear(town).Count} reeds; {LyingSticks(town).Count()} stick pile(s) lying; {town.Supplies.Count} notes from {town.Surveyed.Count} columns";
    }
}
